using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record FolderGrowthItem(string Path, long Bytes, int Entries, int Hidden, bool Partial, string Association)
{
    public double GiB => Math.Round(Bytes / 1073741824d, 3);
}
internal sealed record FolderGrowthSnapshot(DateTimeOffset Date, string Volume, string Root, FolderGrowthItem[] Items, bool Partial, int Method = 1);
internal sealed record FolderGrowthRow(string Path, double GiB, int Hidden, string Completeness, string Association, string Change);
internal static class FolderGrowthReview
{
    private const string Key = "folder-growth-v1";
    internal static FolderGrowthSnapshot[] History() => LocalDatabase.Default.Read<FolderGrowthSnapshot[]>(Key) ?? [];
    private static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Under(string path, string root) => Equal(path, root) || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase);
    internal static string Association(string path, IEnumerable<GuardianApp> apps)
    {
        // Only an explicit registered install directory matching/containing the measured folder.
        // Never infer ownership from similar vendor names, folder names, or process activity.
        var matches = apps.Where(a =>
        {
            var location = ProgramLocations.LocalPath(a.Location);
            return location is not null && !Equal(location, Path.GetPathRoot(location)) && Under(path, location);
        }).Select(a => a.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (matches.Length == 1)
            return "Ruta declarada por " + apps.First(a => Equal(a.Key, matches[0])).Name + "; no prueba de escritura ni propiedad exclusiva";
        return matches.Length > 1 ? "Varias entradas registradas; asociación ambigua" : "Sin asociación registral";
    }
    internal static long? Difference(FolderGrowthSnapshot current, FolderGrowthItem item, FolderGrowthSnapshot? previous)
    {
        if (previous is null || current.Partial || previous.Partial || item.Partial || current.Method != previous.Method || !Equal(current.Volume, previous.Volume) || !Equal(current.Root, previous.Root) || previous.Date >= current.Date)
            return null;
        var old = previous.Items.SingleOrDefault(x => Equal(x.Path, item.Path));
        if (old is null || old.Partial)
            return null;
        return item.Bytes - old.Bytes;
    }
    internal static FolderGrowthRow[] Rows(FolderGrowthSnapshot current, FolderGrowthSnapshot? previous) => current.Items.Select(i =>
    {
        var change = Difference(current, i, previous);
        return new FolderGrowthRow(i.Path, i.GiB, i.Hidden, i.Partial ? "Parcial" : "Metadata revisada", i.Association, change is long n ? $"{n / 1048576d:+0.0;-0.0;0.0} MiB" : "Sin comparación válida");
    }).OrderByDescending(r => r.GiB).ToArray();
    internal static FolderGrowthSnapshot? Previous(FolderGrowthSnapshot current) => History().Where(x => Equal(x.Volume, current.Volume) && Equal(x.Root, current.Root) && x.Method == current.Method && x.Date < current.Date && !x.Partial).OrderByDescending(x => x.Date).FirstOrDefault();
    private static void CheckAncestors(string path)
    {
        for (var dir = new DirectoryInfo(path); dir is not null; dir = dir.Parent)
            if ((dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                throw new IOException("Ruta enlazada o sin conexión; revisión omitida.");
    }
    internal static FolderGrowthSnapshot Capture(string selected, CancellationToken token, Func<bool>? shouldYield = null)
    {
        var root = ProgramLocations.LocalPath(selected) ?? throw new IOException("Selecciona una ruta local válida.");
        var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("Unidad del sistema no disponible.");
        if (!Equal(Path.GetPathRoot(root), system.Root) || !Directory.Exists(root))
            throw new IOException("Selecciona una carpeta existente del disco del sistema.");
        CheckAncestors(root);
        string volume = MigrationNative.VolumeId(system.Root);
        var inventory = ProgramLocations.Last();
        var observed = GuardianStore.State();
        var apps = inventory is not null && (observed.LastInventory is null || inventory.Date > observed.LastInventory.Value) ? inventory.Apps : observed.Apps ?? [];
        var clock = Stopwatch.StartNew();
        bool Stop() => clock.ElapsedMilliseconds >= 8000 || shouldYield?.Invoke() == true;
        var children = new List<string>();
        bool incomplete = false;
        // Includes hidden entries, but never follows reparse points or opens file contents.
        try
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(root))
            {
                token.ThrowIfCancellationRequested();
                if (children.Count >= 100 || Stop())
                {
                    incomplete = true;
                    break;
                }
                children.Add(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete = true; }
        var results = new List<FolderGrowthItem>();
        int totalEntries = 0;
        foreach (var child in children.Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (Stop() || totalEntries >= 12000)
            {
                incomplete = true;
                break;
            }
            long bytes = 0;
            int entries = 0, hidden = 0;
            bool partial = false;
            var pending = new Stack<string>();
            pending.Push(child);
            var budget = Stopwatch.StartNew();
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                if (entries >= 2500 || totalEntries >= 12000 || budget.ElapsedMilliseconds >= 900 || Stop())
                {
                    partial = true;
                    break;
                }
                var path = pending.Pop();
                entries++;
                totalEntries++;
                try
                {
                    var attr = File.GetAttributes(path);
                    if ((attr & FileAttributes.Hidden) != 0)
                        hidden++;
                    if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    {
                        partial = true;
                        continue;
                    }
                    if ((attr & FileAttributes.Directory) == 0)
                    {
                        bytes = checked(bytes + new FileInfo(path).Length);
                        continue;
                    }
                    foreach (var next in Directory.EnumerateFileSystemEntries(path))
                    {
                        token.ThrowIfCancellationRequested();
                        if (entries + pending.Count >= 2500 || budget.ElapsedMilliseconds >= 900 || Stop())
                        {
                            partial = true;
                            break;
                        }
                        pending.Push(next);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException) { partial = true; }
            }
            results.Add(new(child, bytes, entries, hidden, partial, Association(child, apps)));
        }
        if (!Equal(volume, MigrationNative.VolumeId(system.Root)))
            throw new IOException("La identidad del volumen cambió.");
        token.ThrowIfCancellationRequested();
        var snapshot = new FolderGrowthSnapshot(DateTimeOffset.Now, volume, root, results.ToArray(), incomplete);
        // Keep bounded history across different scopes. Partial child rows are never compared.
        var history = History().Prepend(snapshot).Take(24).ToArray();
        LocalDatabase.Default.Write(Key, history);
        return snapshot;
    }
}
