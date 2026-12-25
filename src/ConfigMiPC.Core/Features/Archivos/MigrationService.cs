using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record MigrationPlan(string Source, string Destination, string SourceId, string SourceVolume, string TargetVolume, string TargetSerial, long Bytes, DateTime CreatedUtc, DateTime ModifiedUtc);
internal sealed record MigrationRecord(Guid Id, DateTimeOffset Date, MigrationPlan Plan, string Stage, string? Hash = null, string? DestinationId = null, string? Detail = null)
{
    public string Source => Plan.Source;
    public string Destination => Plan.Destination;
    public double SizeMB => Math.Round(Plan.Bytes / 1048576d, 2);
}
internal sealed record SkippedFile(string Path, string Reason);
internal sealed record MoveReport(int Moved, long Bytes, SkippedFile[] Pending, bool Cancelled, Guid[] Ids);
internal static class MigrationService
{
    internal const int MaxFiles = 500;
    private const string Folder = "ConfigMiPC-Traslados";
    private static string Journal => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "migration-journal");
    private static readonly SemaphoreSlim LocalGate = new(1, 1);
    private static string Normal(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Contains(':') && path.IndexOf(':') != 1 || path.Length < 4)
            throw new IOException("Solo rutas locales absolutas.");
        var p = Path.GetFullPath(path);
        if (p[2..].Contains(':') || !string.Equals(p, path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Ruta no canónica.");
        return p;
    }
    private static bool Under(string path, string root) => path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static void SourceScope(string path)
    {
        RuleStore.AssertAllowed(path);
        var profile = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!AuditService.WatchRoots(CancellationToken.None).Any(root => Under(path, root)) ||
           !AuditService.AllowedPath(path, profile))
            throw new IOException("El origen no está en una carpeta personal elegible de Windows.");
        if (!Movable(Path.GetExtension(path)))
            throw new IOException("Tipo de archivo no admitido: solo documentos, imágenes, audio, video y comprimidos.");
    }
    // Los programas (.exe) quedan fuera: moverlos puede romperlos.
    internal static bool Movable(string extension) =>
        AuditService.Classify(extension).Assessment.StartsWith("Revisar posible traslado", StringComparison.Ordinal) ||
        extension.ToLowerInvariant() is ".zip" or ".7z" or ".rar" or ".iso" or ".msi";
    internal static bool Eligible(string path)
    {
        try
        {
            SourceScope(Normal(path));
            return File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
    // Archivos sueltos de una carpeta; no entra en subcarpetas para no separar proyectos ni programas.
    internal static string[] LooseFiles(string folder) => !Directory.Exists(folder) ? [] :
        Directory.EnumerateFiles(folder).Where(Eligible).Take(MaxFiles).ToArray();
    // Descargas va a D:\Descargas, Documentos a D:\Documentos...; se conservan nombre y subcarpeta.
    internal static string Destination(string source, string profile, string targetRoot, Func<string, bool> taken)
    {
        var wanted = Path.Combine(targetRoot, Folder, Path.GetFileName(source));
        foreach (var route in DownloadService.Routes)
        {
            var old = Path.Combine(profile, route.Name);
            if (Under(source, old))
                wanted = Path.Combine(targetRoot, route.DestinationName, Path.GetRelativePath(old, source));
        }
        var result = wanted;
        for (int n = 2; taken(result); n++)
            result = Path.Combine(Path.GetDirectoryName(wanted)!, $"{Path.GetFileNameWithoutExtension(wanted)} ({n}){Path.GetExtension(wanted)}");
        return result;
    }
    private static void CheckFolder(string path)
    {
        var dir = new DirectoryInfo(path);
        while (dir is not null)
        {
            if (!dir.Exists || (dir.Attributes & (dir.Parent is null ? FileAttributes.ReparsePoint : FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | FileAttributes.Encrypted)) != 0)
                throw new IOException("Carpeta inexistente, protegida o enlazada: " + dir.FullName);
            dir = dir.Parent;
        }
    }
    private static void ValidateTarget(MigrationPlan p, bool requireSpace)
    {
        string root = Path.GetPathRoot(p.Destination)!;
        var v = VolumeService.Read().FirstOrDefault(x => string.Equals(x.Root, root, StringComparison.OrdinalIgnoreCase));
        if (v is null || v.IsSystem || v.Serial != p.TargetSerial || v.Format != "NTFS" ||
           MigrationNative.VolumeId(root) != p.TargetVolume ||
           (requireSpace && (v.FreeBytes < p.Bytes + 1073741824L || v.FreeBytes < 10L * 1073741824)))
            throw new IOException("Destino distinto, no disponible, no NTFS o con espacio insuficiente.");
        if (!DownloadService.Routes.Select(r => r.DestinationName).Append(Folder).Any(name => Under(p.Destination, Path.Combine(root, name))))
            throw new IOException("Destino fuera de las carpetas de traslado.");
        // La carpeta puede no existir todavía: se comprueba la primera que exista.
        var existing = Path.GetDirectoryName(p.Destination)!;
        while (!Directory.Exists(existing))
            existing = Path.GetDirectoryName(existing) ?? throw new IOException("Destino no disponible.");
        CheckFolder(existing);
    }
    internal static (MigrationPlan[] Plans, SkippedFile[] Skipped) PreviewMany(IEnumerable<string> paths, CancellationToken token)
    {
        var plans = new List<MigrationPlan>();
        var skipped = new List<SkippedFile>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Sin unidad de destino no hay nada que revisar: se informa una sola vez.
        var target = PreferredPaths.Target();
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (plans.Count >= MaxFiles)
                    throw new IOException($"Se mueven hasta {MaxFiles} archivos por vez.");
                var plan = Preview(path, reserved);
                plans.Add(plan);
                reserved.Add(plan.Destination);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
            { skipped.Add(new(path, ex.Message)); }
        }
        if (target.FreeBytes < plans.Sum(p => p.Bytes) + 1073741824L)
            throw new IOException($"No hay espacio suficiente en {target.Root} para todos esos archivos.");
        return (plans.ToArray(), skipped.ToArray());
    }
    // Copia, comprueba y solo entonces retira el original. Un archivo con problemas no detiene a los demás.
    internal static MoveReport MoveMany(IReadOnlyList<MigrationPlan> plans, CancellationToken token, IProgress<(int Done, int Total, string Name)>? progress = null)
    {
        int moved = 0;
        long bytes = 0;
        var pending = new List<SkippedFile>();
        var ids = new List<Guid>();
        for (int i = 0; i < plans.Count; i++)
        {
            var plan = plans[i];
            progress?.Report((i, plans.Count, Path.GetFileName(plan.Source)));
            try
            {
                token.ThrowIfCancellationRequested();
                var copy = CopyVerified(plan, token);
                SafetyGate.Confirmed(() => RemoveOriginal(copy.Id, token));
                moved++;
                ids.Add(copy.Id);
                bytes += plan.Bytes;
            }
            catch (OperationCanceledException) { return new(moved, bytes, pending.ToArray(), true, ids.ToArray()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { pending.Add(new(plan.Source, ex.Message)); }
        }
        progress?.Report((plans.Count, plans.Count, ""));
        return new(moved, bytes, pending.ToArray(), false, ids.ToArray());
    }
    internal static MigrationPlan Preview(string raw, IReadOnlySet<string>? reserved = null)
    {
        var path = Normal(raw);
        SourceScope(path);
        CheckFolder(Path.GetDirectoryName(path)!);
        var pref = PreferenceStore.Load() ?? throw new IOException("Selecciona primero la unidad secundaria en Configuración inicial.");
        var target = PreferredPaths.Target();
        if (target.Format != "NTFS" || new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS")
            throw new IOException("Esta versión exige NTFS en origen y destino.");
        using var source = MigrationNative.OpenReadLocked(path);
        var id = MigrationNative.Check(source.SafeFileHandle, path);
        var destination = Destination(path, Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), target.Root,
            candidate => File.Exists(candidate) || Directory.Exists(candidate) || reserved?.Contains(candidate) == true);
        var p = new MigrationPlan(path, destination, id, MigrationNative.VolumeId(Path.GetPathRoot(path)!), MigrationNative.VolumeId(target.Root), target.Serial!, source.Length, File.GetCreationTimeUtc(path), File.GetLastWriteTimeUtc(path));
        ValidateTarget(p, true);
        return p;
    }
    private static void Save(MigrationRecord r)
    {
        Directory.CreateDirectory(Journal);
        var path = Path.Combine(Journal, r.Id.ToString("N") + ".json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, r);
                file.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    internal static MigrationRecord[] Records()
    {
        if (!Directory.Exists(Journal))
            return [];
        var records = new List<MigrationRecord>();
        foreach (var path in Directory.EnumerateFiles(Journal, "*.json"))
        {
            try
            {
                var r = JsonSerializer.Deserialize<MigrationRecord>(File.ReadAllText(path));
                if (r is not null)
                    records.Add(r);
            }
            catch (IOException) { }
            catch (JsonException) { }
        }
        return records.OrderByDescending(x => x.Date).ToArray();
    }
    private static MigrationRecord Reload(Guid id) => JsonSerializer.Deserialize<MigrationRecord>(File.ReadAllText(Path.Combine(Journal, id.ToString("N") + ".json"))) ?? throw new IOException("Registro no disponible.");
    private static void ValidateSource(MigrationPlan p, FileStream source)
    {
        SourceScope(p.Source);
        CheckFolder(Path.GetDirectoryName(p.Source)!);
        if (MigrationNative.VolumeId(Path.GetPathRoot(p.Source)!) != p.SourceVolume ||
           MigrationNative.Check(source.SafeFileHandle, p.Source) != p.SourceId || source.Length != p.Bytes ||
           File.GetLastWriteTimeUtc(p.Source) != p.ModifiedUtc || File.GetCreationTimeUtc(p.Source) != p.CreatedUtc)
            throw new IOException("El origen cambió desde la vista previa.");
    }
    private static string Hash(FileStream s, CancellationToken token)
    {
        s.Position = 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        int n;
        while ((n = s.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, n);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }
    private static void Copy(FileStream source, FileStream dest, CancellationToken token)
    {
        source.Position = 0;
        byte[] buffer = new byte[131072];
        int n;
        while ((n = source.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            dest.Write(buffer, 0, n);
        }
        dest.Flush(true);
    }
    private static T Exclusive<T>(Func<T> work)
    {
        if (!LocalGate.Wait(0))
            throw new IOException("Otra operación de traslado está en ejecución.");
        try
        {
            using var gate = new Mutex(false, @"Local\ConfigMiPC.Migration");
            bool owns;
            try
            {
                owns = gate.WaitOne(0);
            }
            catch (AbandonedMutexException) { owns = true; }
            if (!owns)
                throw new IOException("Otra instancia está ejecutando un traslado.");
            try
            {
                return work();
            }
            finally { gate.ReleaseMutex(); }
        }
        finally { LocalGate.Release(); }
    }
    internal static MigrationRecord CopyVerified(MigrationPlan p, CancellationToken token) => Exclusive(() =>
    {
        Normal(p.Source);
        Normal(p.Destination);
        ValidateTarget(p, true);
        using var source = MigrationNative.OpenReadLocked(p.Source);
        ValidateSource(p, source);
        var r = new MigrationRecord(Guid.NewGuid(), DateTimeOffset.Now, p, "Copiando");
        Save(r);
        bool created = false;
        try
        {
            var folder = Path.GetDirectoryName(p.Destination)!;
            Directory.CreateDirectory(folder);
            CheckFolder(folder);
            ValidateTarget(p, true);
            using var dest = new FileStream(p.Destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough);
            created = true;
            var destId = MigrationNative.Check(dest.SafeFileHandle, p.Destination);
            Copy(source, dest, token);
            var hash = Hash(source, token);
            if (dest.Length != p.Bytes || Hash(dest, token) != hash)
                throw new IOException("Verificación SHA-256 fallida.");
            ValidateSource(p, source);
            ValidateTarget(p, false);
            if (MigrationNative.Check(dest.SafeFileHandle, p.Destination) != destId)
                throw new IOException("Cambió el destino.");
            MigrationNative.CopyZone(p.Source, p.Destination);
            MigrationNative.CopyTimes(dest, p.CreatedUtc, p.ModifiedUtc);
            dest.Flush(true);
            r = r with
            {
                Stage = "Copia verificada",
                Hash = hash,
                DestinationId = destId
            };
            Save(r);
            return r;
        }
        catch (Exception ex)
        {
            // Solo se borra la copia a medias que creó esta misma operación; el original sigue intacto.
            bool cleaned = !created || DeletePartial(p.Destination);
            try
            {
                Save(r with { Stage = cleaned ? "No copiado; original intacto" : "Copia incompleta o sin verificar", Detail = ex.Message });
            }
            catch (Exception log) when (log is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine("Traslado: " + log.Message); }
            throw;
        }
    });
    private static bool DeletePartial(string path)
    {
        try
        {
            File.Delete(path);
            return !File.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    internal static MigrationRecord RemoveOriginal(Guid id, CancellationToken token) => Exclusive(() =>
    {
        SafetyGate.RequireRetirement();
        var r = Reload(id);
        var p = r.Plan;
        if (r.Stage != "Copia verificada" || r.Hash is null || r.DestinationId is null)
            throw new IOException("No existe una copia verificada apta.");
        Normal(p.Source);
        Normal(p.Destination);
        ValidateTarget(p, false);
        using var dest = MigrationNative.OpenReadLocked(p.Destination);
        if (MigrationNative.Check(dest.SafeFileHandle, p.Destination) != r.DestinationId || dest.Length != p.Bytes || Hash(dest, token) != r.Hash)
            throw new IOException("La copia cambió; se conserva el original.");
        // A handle with DELETE access and no delete sharing keeps the source identity fixed until closure.
        using (var source = MigrationNative.OpenReadLocked(p.Source, true))
        {
            ValidateSource(p, source);
            if (Hash(source, token) != r.Hash)
                throw new IOException("El original cambió.");
            ValidateTarget(p, false);
            ValidateSource(p, source);
            if (MigrationNative.Check(dest.SafeFileHandle, p.Destination) != r.DestinationId)
                throw new IOException("La copia ya no es verificable.");
            token.ThrowIfCancellationRequested();
            r = r with
            {
                Stage = "Retiro pendiente de confirmación"
            };
            Save(r);
            SafetyGate.RequireRetirement();
            token.ThrowIfCancellationRequested();
            try
            {
                MigrationNative.MarkDelete(source);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // El original no se retiró: el registro vuelve a un estado que permite reintentar.
                Save(r with { Stage = "Copia verificada", Detail = "No se pudo quitar el original: " + ex.Message });
                throw;
            }
        }
        // File.Exists may hide access errors. Require explicit file-not-found response.
        try
        {
            File.GetAttributes(p.Source);
            throw new IOException("El origen aún existe; revisar manualmente.");
        }
        catch (FileNotFoundException) { }
        r = r with
        {
            Stage = "Traslado verificado"
        };
        Save(r);
        return r;
    });
    internal static MigrationRecord Restore(Guid id, CancellationToken token) => Exclusive(() =>
    {
        var r = Reload(id);
        var p = r.Plan;
        if (r.Stage is not ("Traslado verificado" or "Retiro pendiente de confirmación") || r.Hash is null || r.DestinationId is null)
            throw new IOException("Registro no apto para recuperación.");
        Normal(p.Source);
        Normal(p.Destination);
        ValidateTarget(p, false);
        var parent = Path.GetDirectoryName(p.Source)!;
        CheckFolder(parent);
        var profile = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!AuditService.WatchRoots(token).Any(root => Under(p.Source, root)) || !AuditService.AllowedPath(parent, profile) || MigrationNative.VolumeId(Path.GetPathRoot(p.Source)!) != p.SourceVolume)
            throw new IOException("La ubicación original ya no es elegible.");
        if (new DriveInfo(Path.GetPathRoot(p.Source)!).AvailableFreeSpace < p.Bytes + 104857600L)
            throw new IOException("Espacio insuficiente para recuperar.");
        using var source = MigrationNative.OpenReadLocked(p.Destination);
        if (MigrationNative.Check(source.SafeFileHandle, p.Destination) != r.DestinationId || source.Length != p.Bytes || Hash(source, token) != r.Hash)
            throw new IOException("La copia secundaria cambió.");
        if (File.Exists(p.Source))
            throw new IOException("Ya hay un archivo con ese nombre en la ubicación original; no se sobrescribe.");
        bool created = false;
        try
        {
            using var dest = new FileStream(p.Source, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough);
            created = true;
            MigrationNative.Check(dest.SafeFileHandle, p.Source);
            Copy(source, dest, token);
            if (dest.Length != p.Bytes || Hash(dest, token) != r.Hash)
                throw new IOException("Recuperación incompleta; se conserva la copia secundaria.");
            MigrationNative.CopyZone(p.Destination, p.Source);
            MigrationNative.CopyTimes(dest, p.CreatedUtc, p.ModifiedUtc);
            dest.Flush(true);
        }
        catch when (created)
        {
            // Una recuperación a medias no debe quedar en el lugar del original ni impedir reintentar.
            DeletePartial(p.Source);
            throw;
        }
        r = r with
        {
            Stage = "Restaurado (copia secundaria conservada)"
        };
        Save(r);
        return r;
    });
}
