using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ResidueCopy(Guid Id, DateTimeOffset Date, string Program, ReviewFile File, string Backup, string BackupVolume, DateTime CreatedUtc, string State);
internal static class ResidueRecovery
{
    private const string Key = "residue-recovery";
    internal static ResidueCopy[] History() => LocalDatabase.Default.Read<ResidueCopy[]>(Key) ?? [];
    private static void Save(ResidueCopy row)
    {
        var old = History();
        if (old.Length >= 500 && !old.Any(x => x.Id == row.Id))
            throw new IOException("Registro de recuperación lleno; no se descartan copias anteriores automáticamente.");
        LocalDatabase.Default.Write(Key, old.Where(x => x.Id != row.Id).Prepend(row).ToArray());
    }
    internal static bool EligibleName(string path) => Path.GetExtension(path).ToLowerInvariant() is ".tmp" or ".temp";
    private static string AppRoot(string name)
    {
        name = name.Trim();
        if (name.Length < 3 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith('.') || name.EndsWith(' ') || name is "." or ".." || new[] { "ConfigMiPC", "Temp", "Microsoft", "Packages", "Programs" }.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new IOException("Nombre de carpeta no elegible.");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
    }
    internal static bool AllowedFolder(string folder, string root) => string.Equals(folder, root, StringComparison.OrdinalIgnoreCase) || string.Equals(folder, Path.Combine(root, "Temp"), StringComparison.OrdinalIgnoreCase);
    internal static bool MatchesBefore(ReviewFile file, ReviewFile[]? before) => before is not null && before.Any(x => x == file);
    private static void ValidateFolder(string folder, string root)
    {
        if (!AllowedFolder(folder, root))
            throw new IOException("Solo carpeta local exacta y su subcarpeta directa Temp.");
        PreferredPaths.CheckDirectory(root);
        PreferredPaths.CheckDirectory(folder);
        RuleStore.AssertAllowed(root);
        RuleStore.AssertAllowed(folder);
        if (new DriveInfo(Path.GetPathRoot(folder)!).DriveFormat != "NTFS")
            throw new IOException("Origen no NTFS.");
    }
    internal static ReviewFile[] CaptureBefore(GuardianApp app, ResidueCandidate[] candidates, CancellationToken token)
    {
        try
        {
            var root = AppRoot(app.Name);
            if (!candidates.Any(x => x.Kind == "Carpeta" && string.Equals(x.Location, root, StringComparison.OrdinalIgnoreCase)))
                return [];
            if (GuardianInventory.Read(token).Any(a => a.Key != app.Key && ResidueEvidence.Overlaps(a.Location, root)))
                return [];
            return Collect(root, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return []; }
    }
    private static ReviewFile[] Collect(string root, CancellationToken token)
    {
        var list = new List<ReviewFile>();
        long total = 0;
        int seen = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var folder in new[] { root, Path.Combine(root, "Temp") })
        {
            if (!Directory.Exists(folder))
                continue;
            try
            {
                ValidateFolder(folder, root);
                foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
                {
                    token.ThrowIfCancellationRequested();
                    if (++seen > 2000 || list.Count >= 100 || clock.Elapsed > TimeSpan.FromSeconds(8) || GamingSession.KnownGameOrRecordingRunning())
                        return list.ToArray();
                    if (!EligibleName(path))
                        continue;
                    try
                    {
                        CheckFile(path, folder);
                        using var f = MigrationNative.OpenReadLocked(path);
                        if (f.Length > 32L * 1048576 || total + f.Length > 128L * 1048576)
                            continue;
                        total += f.Length;
                        list.Add(CleanupService.ReadLocked(path, f, token, true));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        }
        return list.ToArray();
    }
    private static void CheckFolder(UninstallReviewRecord record, string folder, CancellationToken token)
    {
        if (!UninstallReview.History().Contains(record))
            throw new IOException("Registro no vigente.");
        var root = AppRoot(record.App.Name);
        if (!(ResidueEvidence.History().FirstOrDefault(x => x.Id == record.Id)?.Candidates.Any(x => x.Kind == "Carpeta" && string.Equals(x.Location, root, StringComparison.OrdinalIgnoreCase)) ?? false))
            throw new IOException("No existe evidencia previa de la carpeta.");
        var apps = GuardianInventory.Read(token);
        if (apps.Any(a => a.Key == record.App.Key || string.Equals(a.Name, record.App.Name, StringComparison.OrdinalIgnoreCase) || ResidueEvidence.Overlaps(a.Location, root)))
            throw new IOException("Programa instalado o posible ubicación compartida.");
        ValidateFolder(folder, root);
    }
    private static void CheckFile(string path, string folder)
    {
        if (!string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase) || !EligibleName(path) || File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-7))
            throw new IOException("Solo temporales .tmp/.temp directos de más de siete días.");
        RuleStore.AssertAllowed(path);
    }
    internal static ReviewFile[] Scan(UninstallReviewRecord record, CancellationToken token)
    {
        var root = AppRoot(record.App.Name);
        CheckFolder(record, root, token);
        var before = ResidueEvidence.History().FirstOrDefault(x => x.Id == record.Id)?.Temporaries;
        if (before is null)
            throw new IOException("Registro anterior sin evidencia individual; no se autoriza retiro. Puedes revisar carpetas manualmente.");
        return Collect(root, token).Where(file => MatchesBefore(file, before)).ToArray();
    }
    private static void CopyVerified(FileStream source, string destination, string hash, DateTime created, DateTime modified, CancellationToken token)
    {
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough);
        MigrationNative.Check(output.SafeFileHandle, destination);
        source.Position = 0;
        var buffer = new byte[131072];
        int n;
        while ((n = source.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            output.Write(buffer, 0, n);
        }
        output.Flush(true);
        if (output.Length != source.Length || CleanupService.Hash(output, token) != hash || CleanupService.Hash(source, token) != hash)
            throw new IOException("Copia no verificada; origen conservado.");
        MigrationNative.CopyTimes(output, created, modified);
        output.Flush(true);
    }
    internal static ResidueCopy Retire(UninstallReviewRecord record, ReviewFile file, CancellationToken token) => CleanupService.Exclusive(() =>
    {
        var folder = Path.GetDirectoryName(file.Path)!;
        CheckFolder(record, folder, token);
        CheckFile(file.Path, folder);
        if (!MatchesBefore(file, ResidueEvidence.History().FirstOrDefault(x => x.Id == record.Id)?.Temporaries))
            throw new IOException("Archivo no coincide con captura individual previa.");
        SafetyGate.RequireRetirement();
        using var source = MigrationNative.OpenReadLocked(file.Path, true);
        CleanupService.Revalidate(file, source, token);
        if (file.Bytes > 32L * 1048576 || file.Hash.Length != 64)
            throw new IOException("Archivo fuera de límites.");
        var target = PreferredPaths.Target();
        var volume = MigrationNative.VolumeId(target.Root);
        if (volume == file.Volume)
            throw new IOException("Se requiere otra unidad.");
        var dir = Path.Combine(target.Root, "ConfigMiPC-Residuos");
        PreferredPaths.EnsureSafeDirectory(dir, target);
        var id = Guid.NewGuid();
        var backup = Path.Combine(dir, id.ToString("N") + ".tmp");
        var row = new ResidueCopy(id, DateTimeOffset.Now, record.App.Name, file, backup, volume, File.GetCreationTimeUtc(file.Path), "Copia pendiente; origen conservado");
        Save(row);
        CopyVerified(source, backup, file.Hash, row.CreatedUtc, file.ModifiedUtc, token);
        using var verified = MigrationNative.OpenReadLocked(backup);
        if (CleanupService.Hash(verified, token) != file.Hash || MigrationNative.VolumeId(target.Root) != volume)
            throw new IOException("Respaldo no confirmado.");
        Save(row with
        {
            State = "Copia verificada; retiro pendiente"
        });
        CheckFolder(record, folder, token);
        CheckFile(file.Path, folder);
        CleanupService.Revalidate(file, source, token);
        token.ThrowIfCancellationRequested();
        SafetyGate.RequireRetirement();
        if (MigrationNative.VolumeId(target.Root) != volume)
            throw new IOException("Cambió unidad de respaldo.");
        if (GamingSession.KnownGameOrRecordingRunning())
            throw new IOException("Juego o grabación iniciados; copia conservada, retiro aplazado.");
        MigrationNative.MarkDelete(source);
        source.Dispose();
        RequireAbsent(file.Path);
        row = row with
        {
            State = "Retiro verificado; copia conservada"
        };
        Save(row);
        return row;
    });
    private static void RequireAbsent(string path)
    {
        try
        {
            File.GetAttributes(path);
            throw new IOException("La ruta sigue ocupada o visible; no se confirma ausencia.");
        }
        catch (FileNotFoundException) { }
    }
    internal static bool CanReviewRestore(string state) => state is "Retiro verificado; copia conservada" or "Copia verificada; retiro pendiente" or "Recuperación pendiente; copia conservada";
    internal static void Restore(ResidueCopy row, CancellationToken token) => CleanupService.Exclusive(() =>
    {
        if (!History().Contains(row) || !CanReviewRestore(row.State))
            throw new IOException("Registro no recuperable automáticamente; revisar copias pendientes.");
        var folder = Path.GetDirectoryName(row.File.Path)!;
        var expected = AppRoot(row.Program);
        if (!AllowedFolder(folder, expected) || !EligibleName(row.File.Path))
            throw new IOException("Ruta original no válida.");
        ValidateFolder(folder, expected);
        PreferredPaths.CheckDirectory(folder);
        RuleStore.AssertAllowed(row.File.Path);
        if (MigrationNative.VolumeId(Path.GetPathRoot(row.File.Path)!) != row.File.Volume || MigrationNative.VolumeId(Path.GetPathRoot(row.Backup)!) != row.BackupVolume)
            throw new IOException("Identidad de volumen cambió.");
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(row.Backup)!);
        using var source = MigrationNative.OpenReadLocked(row.Backup);
        if (source.Length != row.File.Bytes || CleanupService.Hash(source, token) != row.File.Hash)
            throw new IOException("Copia alterada.");
        RequireAbsent(row.File.Path);
        Save(row with
        {
            State = "Recuperación pendiente; copia conservada"
        });
        var staging = row.File.Path + "." + Guid.NewGuid().ToString("N") + ".configmipc-partial";
        CopyVerified(source, staging, row.File.Hash, row.CreatedUtc, row.File.ModifiedUtc, token);
        token.ThrowIfCancellationRequested();
        PreferredPaths.CheckDirectory(folder);
        RuleStore.AssertAllowed(row.File.Path);
        RequireAbsent(row.File.Path);
        if (MigrationNative.VolumeId(Path.GetPathRoot(row.File.Path)!) != row.File.Volume || GamingSession.KnownGameOrRecordingRunning())
            throw new IOException("Cambió el volumen o la actividad; copia conservada.");
        File.Move(staging, row.File.Path, false);
        using var restored = MigrationNative.OpenReadLocked(row.File.Path);
        if (CleanupService.Hash(restored, token) != row.File.Hash)
            throw new IOException("Recuperación no confirmada; copia conservada.");
        Save(row with
        {
            State = "Recuperado; copia conservada"
        });
        return true;
    });
}
