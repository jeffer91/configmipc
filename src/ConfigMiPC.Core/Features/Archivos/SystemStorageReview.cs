using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record StorageScope(string Category, string Path, string Advice);
internal sealed record StorageScopeResult(string Category, string Path, string Advice, long Bytes, int Entries, int Hidden, int Skipped, bool Partial)
{
    public double GB => Math.Round(Bytes / 1073741824d, 2);
}
internal sealed record SystemStorageSnapshot(DateTimeOffset Date, string Root, StorageScopeResult[] Rows, bool Partial);
internal static class SystemStorageReview
{
    internal static string Level(long free, long total)
    {
        if (total <= 0)
            return "No disponible";
        double ratio = (double)free / total;
        return free < 10L * 1073741824 || ratio < .15 ? "CRÍTICO" : ratio < .25 ? "ALERTA" : ratio < .30 ? "PRECAUCIÓN" : ratio < .40 ? "NORMAL" : "ÓPTIMO";
    }
    internal static long Growth(GuardianDisk[] prior, GuardianDisk current)
    {
        var relevant = prior.Where(d => d.Root == current.Root && d.Serial == current.Serial && d.TotalBytes == current.TotalBytes && d.Date < current.Date && d.Date >= current.Date.AddMinutes(-15)).ToArray();
        return relevant.Length == 0 ? 0 : Math.Max(0, relevant.Max(d => d.FreeBytes) - current.FreeBytes);
    }
    internal static SystemStorageSnapshot? Last() => LocalDatabase.Default.Read<SystemStorageSnapshot>("system-storage-review");
    private static bool Under(string path, string root) => string.Equals(path, root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase);
    internal static SystemStorageSnapshot Capture(CancellationToken token, Func<bool>? yield = null)
    {
        var sys = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("Unidad del sistema no disponible.");
        var scopes = new List<StorageScope>();
        void Add(string category, string? path, string advice)
        {
            var p = ProgramLocations.LocalPath(path);
            if (p is null || !Under(p, sys.Root) || string.Equals(p, sys.Root, StringComparison.OrdinalIgnoreCase) || scopes.Any(x => string.Equals(x.Path, p, StringComparison.OrdinalIgnoreCase)))
                return;
            scopes.Add(new(category, p, advice));
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Add("Temporales de usuario", Path.GetTempPath(), "Revisar temporales con herramientas oficiales; nunca trasladar archivos activos.");
        Add("Temporales locales", Path.Combine(local, "Temp"), "Revisar limpieza compatible; no borrar en uso.");
        Add("Cachés de desarrollo", Path.Combine(local, "pip", "Cache"), "Configurar pip desde Archivos / Cachés.");
        Add("Datos locales", local, "Revisión por aplicación; no trasladar AppData completo.");
        Add("Datos itinerantes", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Revisar configuraciones individuales.");
        Add("Datos LocalLow", Path.Combine(profile, "AppData", "LocalLow"), "No trasladar globalmente.");
        Add("Programas", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Consultar gestor de ubicaciones.");
        Add("Programas x86", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Consultar gestor de ubicaciones.");
        Add("Datos compartidos", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "No mover ProgramData globalmente.");
        Add("Windows", Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Protegido; usar almacenamiento de Windows.");
        foreach (var route in DownloadService.Routes)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                Add(route.Label, DownloadService.Current(route.Name), "Configurar destino personal compatible en unidad preferida.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception) { }
        }
        Add("Otros datos del perfil", profile, "Revisar origen; no trasladar el perfil.");
        bool incomplete = false;
        try
        {
            int count = 0;
            foreach (var path in Directory.EnumerateFileSystemEntries(sys.Root))
            {
                token.ThrowIfCancellationRequested();
                if (++count > 80)
                {
                    incomplete = true;
                    break;
                }
                Add("Otros / sistema", path, "Origen no confirmado; no retirar ni mover automáticamente.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete = true; }
        var clock = Stopwatch.StartNew();
        var rows = new List<StorageScopeResult>();
        foreach (var scope in scopes)
        {
            token.ThrowIfCancellationRequested();
            if (clock.ElapsedMilliseconds > 12000 || yield?.Invoke() == true)
            {
                incomplete = true;
                break;
            }
            long bytes = 0;
            int entries = 0, hidden = 0, skipped = 0;
            bool partial = false;
            var pending = new Stack<string>();
            pending.Push(scope.Path);
            var perScope = Stopwatch.StartNew();
            // Read metadata only. Disjoint scopes: do not traverse any separately listed root.
            var excluded = scopes.Where(x => !string.Equals(x.Path, scope.Path, StringComparison.OrdinalIgnoreCase) && Under(x.Path, scope.Path)).Select(x => x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            try
            {
                // Check ancestors without following junctions. Hidden/system metadata is allowed for read-only review.
                for (var parent = new DirectoryInfo(Path.GetDirectoryName(scope.Path)!); parent is not null; parent = parent.Parent)
                    if ((parent.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                        throw new IOException("Antecesor enlazado o sin conexión.");
                while (pending.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (entries >= 1800 || perScope.ElapsedMilliseconds > 750 || clock.ElapsedMilliseconds > 12000 || entries % 128 == 0 && yield?.Invoke() == true)
                    {
                        partial = true;
                        break;
                    }
                    var path = pending.Pop();
                    if (excluded.Contains(path))
                        continue;
                    entries++;
                    try
                    {
                        var attr = File.GetAttributes(path);
                        if ((attr & FileAttributes.Hidden) != 0)
                            hidden++;
                        if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                        {
                            skipped++;
                            continue;
                        }
                        if ((attr & FileAttributes.Directory) != 0)
                        {
                            foreach (var child in Directory.EnumerateFileSystemEntries(path))
                            {
                                token.ThrowIfCancellationRequested();
                                if (pending.Count + entries >= 1800 || perScope.ElapsedMilliseconds > 750)
                                {
                                    partial = true;
                                    break;
                                }
                                if (!excluded.Contains(child))
                                    pending.Push(child);
                            }
                        }
                        else
                            bytes = checked(bytes + new FileInfo(path).Length);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException) { skipped++; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { skipped++; }
            rows.Add(new(scope.Category, scope.Path, scope.Advice, bytes, entries, hidden, skipped, partial || skipped > 0));
        }
        var result = new SystemStorageSnapshot(DateTimeOffset.Now, sys.Root, rows.ToArray(), incomplete || rows.Any(r => r.Partial));
        token.ThrowIfCancellationRequested();
        LocalDatabase.Default.Write("system-storage-review", result);
        return result;
    }
}
