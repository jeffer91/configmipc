using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record BackupPayload(int Schema, DateTimeOffset Date, TargetPreference? Target, RuleSettings Rules, GuardianSettings Guardian, UsageProfile Profile, GuardianApp[] Inventory);
internal sealed record BackupEnvelope(string Payload, string Sha256);
internal static class BackupService
{
    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal static string LocalPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.Length < 4 || path[2..].Contains(':') || !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Ruta local absoluta requerida.");
        return path;
    }
    private static void CheckOutput(string path, string sourceVolume, long bytes)
    {
        LocalPath(path);
        var root = Path.GetPathRoot(path)!;
        var drive = new DriveInfo(root);
        if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || drive.DriveFormat != "NTFS")
            throw new IOException("Destino local fijo o extraíble NTFS requerido.");
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        if (MigrationNative.VolumeId(root) == sourceVolume || drive.AvailableFreeSpace < bytes + 104857600L)
            throw new IOException("Usa otro volumen con espacio suficiente.");
    }
    internal static void Export(string path, CancellationToken token)
    {
        var data = new BackupPayload(1, DateTimeOffset.Now, PreferenceStore.Load(), RuleStore.Load(), GuardianStore.Settings(), ProfileService.Load(), GuardianInventory.Read(token));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data);
        if (bytes.Length > 8 * 1024 * 1024)
            throw new IOException("Inventario supera el tamaño de exportación.");
        var envelope = new BackupEnvelope(Convert.ToBase64String(bytes), Digest(bytes));
        CheckOutput(path, MigrationNative.VolumeId(Path.GetPathRoot(Environment.SystemDirectory)!), bytes.Length * 2L);
        token.ThrowIfCancellationRequested();
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(output, envelope);
            output.Flush(true);
        }
        _ = Read(path);
        LocalHistory.Add("Respaldo", path, "Exportación verificada");
    }
    internal static BackupPayload Read(string path)
    {
        LocalPath(path);
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        using var input = MigrationNative.OpenReadLocked(path);
        if (input.Length > 16 * 1024 * 1024)
            throw new IOException("Respaldo excede 16 MB.");
        var envelope = JsonSerializer.Deserialize<BackupEnvelope>(input) ?? throw new IOException("Formato incorrecto.");
        var bytes = Convert.FromBase64String(envelope.Payload);
        if (!string.Equals(Digest(bytes), envelope.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Integridad SHA-256 incorrecta.");
        var data = JsonSerializer.Deserialize<BackupPayload>(bytes) ?? throw new IOException("Contenido no legible.");
        if (data.Schema != 1 || data.Rules is null || data.Guardian is null || data.Profile is null || data.Inventory is null)
            throw new IOException("Versión o contenido incompatible.");
        return data;
    }
    internal static void ImportRules(BackupPayload data)
    {
        var incoming = data.Rules.Rules ?? [];
        var excluded = data.Rules.Exceptions ?? [];
        if (incoming.Length > 500 || excluded.Length > 500 || data.Rules.Level is < 1 or > 4)
            throw new IOException("Políticas fuera de límites.");
        var valid = incoming.Select(r => RuleStore.NewRule(r.Folder, r.Extension, r.MinimumMB, r.MinimumAgeDays) with { Enabled = r.Enabled }).ToArray();
        var exceptions = excluded.Select(e => new PersonalException(Guid.NewGuid(), RuleStore.ValidateScope(e.Path, e.Folder), e.Folder, e.Enabled)).ToArray();
        RuleStore.Change(current => current with
        {
            Rules = current.Rules!.Concat(valid).DistinctBy(r => (r.Folder.ToUpperInvariant(), r.Extension, r.MinimumMB, r.MinimumAgeDays, r.Enabled)).ToArray(),
            Exceptions = current.Exceptions!.Concat(exceptions).DistinctBy(e => (e.Path.ToUpperInvariant(), e.Folder, e.Enabled)).ToArray()
        });
        LocalHistory.Add("Restauración", "Reglas y excepciones", "Preferencias compatibles incorporadas; nivel actual conservado");
    }
    internal static string[] CopyMany(string[] sources, string destination, CancellationToken token)
    {
        if (sources.Length is < 1 or > 500)
            throw new IOException("Selecciona entre 1 y 500 archivos.");
        LocalPath(destination);
        PreferredPaths.CheckDirectory(destination);
        var results = new List<string>();
        foreach (var source in sources.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (GamingSession.KnownGameOrRecordingRunning())
            {
                results.Add("Resto aplazado por juego o grabación; los originales se conservan.");
                break;
            }
            var output = Path.Combine(destination, Path.GetFileName(source));
            try
            {
                CopyPersonal(source, output, token);
                results.Add("Verificado: " + output);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { results.Add("No completado: " + source + " — " + ex.Message); }
        }
        return results.ToArray();
    }
    internal static readonly string[] PersonalFolders = ["Documentos", "Descargas", "Escritorio", "Imagenes", "Musica", "Videos", "Proyectos"];
    internal static void AssertSource(string path)
    {
        LocalPath(path);
        RuleStore.AssertAllowed(path);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        bool personal = AuditService.WatchRoots(CancellationToken.None).Any(r => RuleStore.Under(path, r)) && AuditService.AllowedPath(path, profile);
        if (!personal)
        {
            var target = PreferredPaths.Target();
            personal = PersonalFolders.Any(n => RuleStore.Under(path, Path.Combine(target.Root, n)));
        }
        if (!personal)
            throw new IOException("Origen fuera de las carpetas personales elegibles.");
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
            throw new IOException("Archivo no disponible.");
    }
    internal static void CopyPersonal(string sourcePath, string destination, CancellationToken token)
    {
        LocalPath(sourcePath);
        LocalPath(destination);
        AssertSource(sourcePath);
        if (!AuditService.Classify(Path.GetExtension(sourcePath)).Assessment.StartsWith("Revisar posible traslado", StringComparison.Ordinal))
            throw new IOException("Solo archivos personales compatibles.");
        using var source = MigrationNative.OpenReadLocked(sourcePath);
        var volume = MigrationNative.VolumeId(Path.GetPathRoot(sourcePath)!);
        CheckOutput(destination, volume, source.Length);
        if (!string.Equals(Path.GetExtension(sourcePath), Path.GetExtension(destination), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Conserva la extensión del archivo.");
        var destVolume = MigrationNative.VolumeId(Path.GetPathRoot(destination)!);
        var hash = CleanupService.Hash(source, token);
        source.Position = 0;
        LocalHistory.Add("Respaldo", destination, "Copia iniciada; origen conservado");
        var staging = destination + "." + Guid.NewGuid().ToString("N") + ".configmipc-partial";
        if (File.Exists(destination))
            throw new IOException("El destino ya existe; no se sobrescribe.");
        using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough))
        {
            MigrationNative.Check(output.SafeFileHandle, staging);
            byte[] buffer = new byte[131072];
            int n;
            while ((n = source.Read(buffer)) > 0)
            {
                token.ThrowIfCancellationRequested();
                output.Write(buffer, 0, n);
            }
            output.Flush(true);
            if (output.Length != source.Length || CleanupService.Hash(output, token) != hash || CleanupService.Hash(source, token) != hash || MigrationNative.VolumeId(Path.GetPathRoot(destination)!) != destVolume)
                throw new IOException("Copia incompleta o no verificable; origen conservado.");
            MigrationNative.CopyTimes(output, File.GetCreationTimeUtc(sourcePath), File.GetLastWriteTimeUtc(sourcePath));
            output.Flush(true);
        }
        token.ThrowIfCancellationRequested();
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(destination)!);
        if (MigrationNative.VolumeId(Path.GetPathRoot(destination)!) != destVolume)
            throw new IOException("Cambió el destino; se conserva el archivo parcial.");
        File.Move(staging, destination, false);
        LocalHistory.Add("Respaldo", destination, "Copia SHA-256 verificada; origen conservado");
    }
}
