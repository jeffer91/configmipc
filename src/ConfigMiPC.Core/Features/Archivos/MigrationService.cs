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
internal static class MigrationService
{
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
        if (!AuditService.Classify(Path.GetExtension(path)).Assessment.StartsWith("Revisar posible traslado", StringComparison.Ordinal))
            throw new IOException("Tipo no admitido: solo documentos, imágenes, audio y video personal.");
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
        var folder = Path.Combine(root, "ConfigMiPC-Traslados");
        if (!string.Equals(Path.GetDirectoryName(p.Destination), folder, StringComparison.OrdinalIgnoreCase) || !Under(p.Destination, folder))
            throw new IOException("Destino fuera de la carpeta de traslados.");
        CheckFolder(root);
        if (Directory.Exists(folder))
            CheckFolder(folder);
    }
    internal static MigrationPlan Preview(string raw)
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
        var destination = Path.Combine(target.Root, "ConfigMiPC-Traslados", Path.GetFileNameWithoutExtension(path) + "-" + Guid.NewGuid().ToString("N")[..12] + Path.GetExtension(path));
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
        try
        {
            var folder = Path.GetDirectoryName(p.Destination)!;
            Directory.CreateDirectory(folder);
            CheckFolder(folder);
            ValidateTarget(p, true);
            using var dest = new FileStream(p.Destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough);
            var destId = MigrationNative.Check(dest.SafeFileHandle, p.Destination);
            Copy(source, dest, token);
            var hash = Hash(source, token);
            if (dest.Length != p.Bytes || Hash(dest, token) != hash)
                throw new IOException("Verificación SHA-256 fallida.");
            ValidateSource(p, source);
            ValidateTarget(p, false);
            if (MigrationNative.Check(dest.SafeFileHandle, p.Destination) != destId)
                throw new IOException("Cambió el destino.");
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
        catch (Exception ex) { try { Save(r with { Stage = "Copia incompleta o sin verificar", Detail = ex.Message }); } catch { } throw; }
    });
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
            MigrationNative.MarkDelete(source);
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
        using var dest = new FileStream(p.Source, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 131072, FileOptions.WriteThrough);
        MigrationNative.Check(dest.SafeFileHandle, p.Source);
        Copy(source, dest, token);
        if (dest.Length != p.Bytes || Hash(dest, token) != r.Hash)
            throw new IOException("Recuperación incompleta; se conserva la copia secundaria.");
        MigrationNative.CopyTimes(dest, p.CreatedUtc, p.ModifiedUtc);
        dest.Flush(true);
        r = r with
        {
            Stage = "Restaurado (copia secundaria conservada)"
        };
        Save(r);
        return r;
    });
}
