using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record DuplicateItem(string Group, ReviewFile File)
{
    public string Path => File.Path;
    public double SizeMB => File.SizeMB;
    public DateTime Modified => File.ModifiedUtc.ToLocalTime();
}
internal sealed record DuplicateScan(DuplicateItem[] Items, int Examined, int Skipped, bool Partial, long CandidateBytes);
internal static class DuplicateService
{
    private static readonly string[] SecondaryFolders = ["Documentos", "Descargas", "Imagenes", "Musica", "Videos", "Escritorio"];
    private static readonly HashSet<string> ExcludedNames = new(StringComparer.OrdinalIgnoreCase) { "AppData", "Windows", "Program Files", "Program Files (x86)", "ProgramData", "OneDrive", "Dropbox", "Google Drive", ".git", "node_modules", ".venv", "venv" };
    private const FileAttributes Excluded = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | FileAttributes.Encrypted | FileAttributes.Compressed | FileAttributes.SparseFile | FileAttributes.ReadOnly;
    private static string[] Roots()
    {
        var result = AuditService.WatchRoots(CancellationToken.None).ToList();
        try
        {
            var target = PreferredPaths.Target();
            result.AddRange(SecondaryFolders.Select(n => Path.Combine(target.Root, n)).Where(Directory.Exists));
        }
        catch (IOException) { }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    private static bool Under(string path, string root) => path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    private static bool SafeComponents(string path, string root)
    {
        if (!Under(path, root) && !string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return false;
        var current = path;
        while (true)
        {
            var name = Path.GetFileName(current);
            if (ExcludedNames.Contains(name) || name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Dropbox", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Google Drive", StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(current) & Excluded) != 0)
                return false;
            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
                return true;
            current = Path.GetDirectoryName(current) ?? throw new IOException("Ruta fuera de alcance.");
        }
    }
    private static void Check(string path, string[] roots, RuleSettings rules)
    {
        var root = roots.FirstOrDefault(r => Under(path, r)) ?? throw new IOException("Ruta fuera del alcance personal.");
        if (!string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase) || new DriveInfo(Path.GetPathRoot(path)!).DriveFormat != "NTFS" ||
           !SafeComponents(path, root) || RuleStore.Excluded(path, rules) ||
           !AuditService.Classify(Path.GetExtension(path)).Assessment.StartsWith("Revisar posible traslado", StringComparison.Ordinal))
            throw new IOException("Archivo no compatible con revisión de duplicados.");
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
    }
    internal static DuplicateScan Scan(CancellationToken token, IProgress<string>? progress)
    {
        var roots = Roots();
        var rules = RuleStore.Load();
        var pending = new Stack<string>(roots);
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bySize = new Dictionary<long, List<string>>();
        var watch = Stopwatch.StartNew();
        int examined = 0, skipped = 0;
        bool partial = false;
        while (pending.Count > 0 && !partial)
        {
            token.ThrowIfCancellationRequested();
            var folder = pending.Pop();
            if (watch.Elapsed > TimeSpan.FromSeconds(90) || examined >= 25000)
            {
                partial = true;
                break;
            }
            try
            {
                var root = roots.FirstOrDefault(r => Under(folder, r) || string.Equals(folder, r, StringComparison.OrdinalIgnoreCase));
                if (root is null || !SafeComponents(folder, root) || RuleStore.Excluded(folder, rules))
                {
                    skipped++;
                    continue;
                }
                PreferredPaths.CheckDirectory(folder);
                foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                {
                    token.ThrowIfCancellationRequested();
                    if (++examined > 25000 || watch.Elapsed > TimeSpan.FromSeconds(90))
                    {
                        partial = true;
                        break;
                    }
                    if (examined % 500 == 0)
                        progress?.Report($"Revisando {examined:N0} entradas...");
                    try
                    {
                        var attr = File.GetAttributes(path);
                        if ((attr & Excluded) != 0)
                        {
                            skipped++;
                            continue;
                        }
                        if ((attr & FileAttributes.Directory) != 0)
                        {
                            if (!ExcludedNames.Contains(Path.GetFileName(path)))
                                pending.Push(path);
                            continue;
                        }
                        if (!seenPaths.Add(path))
                            continue;
                        Check(path, roots, rules);
                        long size = new FileInfo(path).Length;
                        if (size < 1048576L)
                            continue;
                        if (!bySize.TryGetValue(size, out var list))
                        {
                            list = [];
                            bySize.Add(size, list);
                        }
                        list.Add(path);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { skipped++; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { skipped++; }
        }
        var hashWatch = Stopwatch.StartNew();
        long hashed = 0;
        var groups = new List<DuplicateItem>();
        long candidateBytes = 0;
        foreach (var (size, paths) in bySize.Where(x => x.Value.Count > 1).OrderBy(x => x.Key))
        {
            if (hashWatch.Elapsed > TimeSpan.FromSeconds(120) || hashed >= 8L * 1073741824)
            {
                partial = true;
                break;
            }
            var byHash = new Dictionary<string, List<ReviewFile>>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (hashWatch.Elapsed > TimeSpan.FromSeconds(120) || size > 8L * 1073741824 - hashed)
                {
                    partial = true;
                    break;
                }
                try
                {
                    Check(path, roots, rules);
                    using var file = MigrationNative.OpenReadLocked(path);
                    if (file.Length != size)
                    {
                        skipped++;
                        continue;
                    }
                    hashed += size;
                    var item = CleanupService.ReadLocked(path, file, token, true);
                    if (!byHash.TryGetValue(item.Hash, out var list))
                    {
                        list = [];
                        byHash.Add(item.Hash, list);
                    }
                    if (!list.Any(x => x.Identity == item.Identity && x.Volume == item.Volume))
                        list.Add(item);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { skipped++; }
            }
            foreach (var same in byHash.Values.Where(x => x.Count > 1))
            {
                var group = Guid.NewGuid().ToString("N")[..12];
                if (groups.Count + same.Count > 1000)
                {
                    partial = true;
                    break;
                }
                groups.AddRange(same.Select(f => new DuplicateItem(group, f)));
                candidateBytes += (same.Count - 1) * size;
            }
            if (groups.Count >= 1000)
            {
                partial = true;
                break;
            }
            progress?.Report($"Contenido comprobado: {hashed / 1048576d:N0} MB");
        }
        return new(groups.ToArray(), examined, skipped, partial, candidateBytes);
    }
    internal static CleanupEvent RemoveDuplicate(DuplicateItem remove, DuplicateItem keep, CancellationToken token) => CleanupService.Exclusive(() =>
    {
        if (remove.Group != keep.Group || remove.File.Hash.Length != 64 || remove.File.Hash != keep.File.Hash ||
           string.Equals(remove.Path, keep.Path, StringComparison.OrdinalIgnoreCase) ||
           (remove.File.Identity == keep.File.Identity && remove.File.Volume == keep.File.Volume))
            throw new IOException("Selecciona dos archivos distintos del mismo grupo.");
        var roots = Roots();
        var rules = RuleStore.Load();
        Check(remove.Path, roots, rules);
        Check(keep.Path, roots, rules);
        using var kept = MigrationNative.OpenReadLocked(keep.Path);
        using var source = MigrationNative.OpenReadLocked(remove.Path, true);
        CleanupService.Revalidate(keep.File, kept, token);
        CleanupService.Revalidate(remove.File, source, token);
        Check(remove.Path, roots, RuleStore.Load());
        Check(keep.Path, roots, RuleStore.Load());
        if (MigrationNative.Check(kept.SafeFileHandle, keep.Path) != keep.File.Identity ||
           MigrationNative.VolumeId(Path.GetPathRoot(keep.Path)!) != keep.File.Volume ||
           MigrationNative.VolumeId(Path.GetPathRoot(remove.Path)!) != remove.File.Volume)
            throw new IOException("Cambió la identidad del volumen o de la copia conservada.");
        token.ThrowIfCancellationRequested();
        return CleanupService.Remove(source, remove.File, "Duplicado", keep.Path);
    });
}
