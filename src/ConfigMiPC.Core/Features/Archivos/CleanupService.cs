using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ReviewFile(string Path, long Bytes, DateTime ModifiedUtc, string Identity, string Volume, string Hash)
{
    public double SizeMB => Math.Round(Bytes / 1048576d, 2);
}
internal sealed record CleanupScan(ReviewFile[] Files, int Skipped, bool Partial);
internal sealed record CleanupEvent(Guid Id, DateTimeOffset Date, string Action, string Path, string? KeptPath, long Bytes, string State, string? Detail = null);
internal static class CleanupService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string Journal => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "cleanup-history");
    private static string TempRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
    private static bool IsNtfs(string path) => new DriveInfo(Path.GetPathRoot(path)!).DriveFormat == "NTFS";
    internal static void CheckTemp(string path)
    {
        var root = TempRoot;
        if (!string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase) ||
           !string.Equals(Path.GetExtension(path), ".tmp", StringComparison.OrdinalIgnoreCase) ||
           !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase) ||
           !IsNtfs(path) || File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-7))
            throw new IOException("Solo temporales .tmp de más de siete días en la carpeta local Temp, sin subcarpetas.");
        PreferredPaths.CheckDirectory(root);
        RuleStore.AssertAllowed(path);
    }
    internal static ReviewFile ReadLocked(string path, FileStream stream, CancellationToken token, bool hash)
    {
        var id = MigrationNative.Check(stream.SafeFileHandle, path);
        var modified = File.GetLastWriteTimeUtc(path);
        var size = stream.Length;
        var volume = MigrationNative.VolumeId(Path.GetPathRoot(path)!);
        string digest = hash ? Hash(stream, token) : "";
        if (File.GetLastWriteTimeUtc(path) != modified || stream.Length != size || MigrationNative.Check(stream.SafeFileHandle, path) != id)
            throw new IOException("El archivo cambió durante la revisión.");
        return new(path, size, modified, id, volume, digest);
    }
    internal static string Hash(FileStream stream, CancellationToken token)
    {
        stream.Position = 0;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        int count;
        while ((count = stream.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, count);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }
    internal static void Revalidate(ReviewFile expected, FileStream stream, CancellationToken token)
    {
        var actual = ReadLocked(expected.Path, stream, token, expected.Hash.Length > 0);
        if (actual != expected)
            throw new IOException("El archivo cambió desde la revisión.");
    }
    // Cálculo rápido con nombres, fechas y tamaños; no abre los archivos.
    internal static long Estimate(CancellationToken token)
    {
        if (!Directory.Exists(TempRoot))
            return 0;
        long bytes = 0;
        var limit = DateTime.UtcNow.AddDays(-7);
        foreach (var file in new DirectoryInfo(TempRoot).EnumerateFiles("*.tmp").Take(5000))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (file.LastWriteTimeUtc < limit && file.Length <= 32L * 1048576)
                    bytes += file.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return Math.Min(bytes, 512L * 1048576);
    }
    internal static CleanupScan Scan(CancellationToken token)
    {
        var root = TempRoot;
        if (!Directory.Exists(root))
            return new([], 0, false);
        PreferredPaths.CheckDirectory(root);
        var list = new List<ReviewFile>();
        var skipped = 0;
        var seen = 0;
        long hashed = 0;
        var watch = Stopwatch.StartNew();
        bool partial = false;
        foreach (var path in Directory.EnumerateFiles(root, "*.tmp", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            if (++seen > 5000 || watch.Elapsed > TimeSpan.FromSeconds(30))
            {
                partial = true;
                break;
            }
            try
            {
                CheckTemp(path);
                using var stream = MigrationNative.OpenReadLocked(path);
                if (stream.Length > 32L * 1048576 || hashed + stream.Length > 512L * 1048576)
                {
                    skipped++;
                    partial = true;
                    continue;
                }
                hashed += stream.Length;
                list.Add(ReadLocked(path, stream, token, true));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { skipped++; }
        }
        return new(list.OrderByDescending(x => x.Bytes).ToArray(), skipped, partial);
    }
    private static void Write(CleanupEvent e)
    {
        Directory.CreateDirectory(Journal);
        var path = Path.Combine(Journal, e.Id.ToString("N") + ".json");
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, e);
                file.Flush(true);
            }
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    internal static T Exclusive<T>(Func<T> action)
    {
        if (!Gate.Wait(0))
            throw new IOException("Otra limpieza está en ejecución.");
        try
        {
            using var mutex = new Mutex(false, @"Local\ConfigMiPC.Migration");
            bool owns;
            try
            {
                owns = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException) { owns = true; }
            if (!owns)
                throw new IOException("Existe otra operación de archivos.");
            try
            {
                return action();
            }
            finally { mutex.ReleaseMutex(); }
        }
        finally { Gate.Release(); }
    }
    internal static CleanupEvent RemoveTemp(ReviewFile item, CancellationToken token) => Exclusive(() =>
    {
        CheckTemp(item.Path);
        using var source = MigrationNative.OpenReadLocked(item.Path, true);
        Revalidate(item, source, token);
        CheckTemp(item.Path);
        token.ThrowIfCancellationRequested();
        return Remove(source, item, "Temporal", null);
    });
    // Un temporal en uso o que cambió se conserva y no detiene a los demás.
    internal static (int Removed, long Bytes, int Kept) RemoveTemps(IReadOnlyList<ReviewFile> items, CancellationToken token)
    {
        int removed = 0, kept = 0;
        long bytes = 0;
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                RemoveTemp(item, token);
                removed++;
                bytes += item.Bytes;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { kept++; }
        }
        return (removed, bytes, kept);
    }
    internal static CleanupEvent Remove(FileStream source, ReviewFile item, string action, string? keep)
    {
        SafetyGate.RequireRetirement();
        var record = new CleanupEvent(Guid.NewGuid(), DateTimeOffset.Now, action, item.Path, keep, item.Bytes, "Retiro autorizado; pendiente de comprobación");
        Write(record);
        try
        {
            SafetyGate.RequireRetirement();
            MigrationNative.MarkDelete(source);
            source.Dispose();
            try
            {
                File.GetAttributes(item.Path);
                throw new IOException("El archivo sigue visible; revisar estado.");
            }
            catch (FileNotFoundException) { }
            record = record with
            {
                State = "Retiro verificado"
            };
            Write(record);
            return record;
        }
        catch (Exception ex) { try { Write(record with { Detail = ex.Message }); } catch { } throw; }
    }
    internal static CleanupEvent[] History()
    {
        if (!Directory.Exists(Journal))
            return [];
        var list = new List<CleanupEvent>();
        foreach (var path in Directory.EnumerateFiles(Journal, "*.json"))
        {
            try
            {
                var e = JsonSerializer.Deserialize<CleanupEvent>(File.ReadAllText(path));
                if (e is not null)
                    list.Add(e);
            }
            catch (IOException) { }
            catch (JsonException) { }
        }
        return list.OrderByDescending(x => x.Date).Take(200).ToArray();
    }
}
