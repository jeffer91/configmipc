using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;

internal sealed record AuditItem(string Path, long Bytes, string Category, string Assessment, DateTime Modified)
{
    public double SizeMB => Math.Round(Bytes / 1048576d, 2);
}
internal sealed record CategoryTotal(string Category, int Count, long Bytes)
{
    public double SizeGB => Math.Round(Bytes / 1073741824d, 3);
}
internal sealed record AuditResult(DateTimeOffset Date, string[] Roots, int Entries, int Files, long Bytes, int Skipped, bool Limited, CategoryTotal[] Categories, AuditItem[] Largest, string[] Notices);
internal static class AuditService
{
    private const int MaxEntries = 100000;
    private const int MaxLargest = 200;
    private const FileAttributes ExcludedAttributes = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden | FileAttributes.Offline | FileAttributes.Encrypted;
    private static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    { "AppData","Windows","Program Files","Program Files (x86)","ProgramData","System Volume Information","$Recycle.Bin","OneDrive","Dropbox","Google Drive",".git","node_modules",".venv","venv" };
    private static readonly (string Id, string Name)[] Known = {
        ("B4BFCC3A-DB2C-424C-B029-7FE99A87C641","Desktop"),
        ("FDD39AD0-238F-46AF-ADB4-6C85480369C7","Documents"),
        ("374DE290-123F-4565-9164-39C4925E467B","Downloads"),
        ("33E28130-4E1E-4676-835A-98395C3BC3BB","Pictures"),
        ("4BD8D571-6D19-48D3-BE97-422220080E43","Music"),
        ("18989B1D-99B5-455B-841C-AB7C74E4DDFC","Videos")
    };
    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    private static string? KnownPath(string id)
    {
        var guid = Guid.Parse(id);
        var hr = SHGetKnownFolderPath(ref guid, 0, IntPtr.Zero, out var p);
        try
        {
            return hr == 0 ? Marshal.PtrToStringUni(p) : null;
        }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
    }
    internal static bool AllowedPath(string path, string profile)
    {
        var relative = Path.GetRelativePath(profile, path);
        if (relative == "." || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return false;
        var current = profile;
        try
        {
            if ((File.GetAttributes(current) & ExcludedAttributes) != 0)
                return false;
            foreach (var part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Blocked.Contains(part) || part.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) || part.StartsWith("Dropbox", StringComparison.OrdinalIgnoreCase) || part.StartsWith("Google Drive", StringComparison.OrdinalIgnoreCase))
                    return false;
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & ExcludedAttributes) != 0)
                    return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
    internal static string[] WatchRoots(CancellationToken token, Action<string>? notice = null)
    {
        var profile = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var system = Path.GetPathRoot(Environment.SystemDirectory);
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in Known)
        {
            token.ThrowIfCancellationRequested();
            string? actual = KnownPath(id);
            // Also check the conventional legacy location after redirection.
            foreach (var raw in new[] { actual, Path.Combine(profile, name) }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
                if (!string.Equals(Path.GetPathRoot(path), system, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!Directory.Exists(path))
                    continue;
                if (!AllowedPath(path, profile))
                {
                    notice?.Invoke("Raíz omitida: " + path);
                    continue;
                }
                roots.Add(path);
            }
        }
        return roots.OrderBy(x => x.Length).Where(r => !roots.Any(other => other.Length < r.Length && r.StartsWith(other + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    internal static AuditResult Scan(CancellationToken token, IProgress<string>? progress = null, int maxSeconds = 90, Func<bool>? shouldYield = null)
    {
        var watch = Stopwatch.StartNew();
        long nextCheck = 0;
        void CheckActivity()
        {
            if (shouldYield is not null && watch.ElapsedMilliseconds >= nextCheck)
            {
                nextCheck = watch.ElapsedMilliseconds + 500;
                if (shouldYield())
                    throw new OperationCanceledException("Revisión aplazada por actividad prioritaria.");
            }
        }
        var profile = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var notices = new List<string>();
        void Note(string s)
        {
            if (notices.Count < 100)
                notices.Add(s);
        }
        var minimal = WatchRoots(token, Note);
        var pending = new Stack<string>(minimal);
        var counts = new Dictionary<string, (int Count, long Bytes)>(StringComparer.Ordinal);
        var largest = new PriorityQueue<AuditItem, long>();
        int entries = 0, files = 0, skipped = 0;
        long bytes = 0;
        bool limited = false;
        while (pending.Count > 0 && !limited)
        {
            token.ThrowIfCancellationRequested();
            CheckActivity();
            var folder = pending.Pop();
            if (!AllowedPath(folder, profile))
            {
                skipped++;
                Note("Carpeta omitida: " + folder);
                continue;
            }
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(folder))
                {
                    token.ThrowIfCancellationRequested();
                    CheckActivity();
                    if (entries >= MaxEntries || watch.Elapsed > TimeSpan.FromSeconds(Math.Clamp(maxSeconds, 1, 90)))
                    {
                        limited = true;
                        break;
                    }
                    entries++;
                    if (entries % 1000 == 0)
                        progress?.Report($"Analizados {entries:N0} elementos; {files:N0} archivos medidos.");
                    try
                    {
                        var attr = File.GetAttributes(path);
                        if ((attr & ExcludedAttributes) != 0)
                        {
                            skipped++;
                            continue;
                        }
                        if ((attr & FileAttributes.Directory) != 0)
                        {
                            if (Blocked.Contains(Path.GetFileName(path)))
                            {
                                skipped++;
                                continue;
                            }
                            pending.Push(path);
                            continue;
                        }
                        var info = new FileInfo(path);
                        var size = info.Length;
                        var (category, assessment) = Classify(info.Extension);
                        files++;
                        bytes += size;
                        var previous = counts.GetValueOrDefault(category);
                        counts[category] = (previous.Count + 1, previous.Bytes + size);
                        if (largest.Count < MaxLargest || (largest.TryPeek(out _, out var low) && size > low))
                        {
                            largest.Enqueue(new AuditItem(path, size, category, assessment, info.LastWriteTime), size);
                            if (largest.Count > MaxLargest)
                                largest.Dequeue();
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; Note("No accesible: " + path); }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; Note("No accesible: " + folder); }
        }
        token.ThrowIfCancellationRequested();
        if (minimal.Length == 0)
            Note("No se encontraron carpetas personales elegibles en la unidad del sistema.");
        if (limited)
            Note("Análisis parcial: límite de elementos o tiempo de revisión.");
        return new AuditResult(DateTimeOffset.Now, minimal, entries, files, bytes, skipped, limited,
            counts.Select(c => new CategoryTotal(c.Key, c.Value.Count, c.Value.Bytes)).OrderByDescending(c => c.Bytes).ToArray(),
            largest.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Bytes).ToArray(), notices.ToArray());
    }
    internal static (string Category, string Assessment) Classify(string extension) => extension.ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" or ".m4v" or ".wmv" or ".mpg" or ".mpeg" => ("Videos", "Revisar posible traslado; no verificado"),
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".heic" or ".bmp" or ".tif" or ".tiff" or ".psd" => ("Imágenes", "Revisar posible traslado; no verificado"),
        ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg" or ".aac" or ".wma" => ("Audio", "Revisar posible traslado; no verificado"),
        ".pdf" or ".docx" or ".xlsx" or ".pptx" or ".txt" or ".odt" or ".doc" or ".xls" or ".ppt" or ".csv" or ".rtf" or ".ods" or ".epub" => ("Documentos", "Revisar posible traslado; no verificado"),
        ".zip" or ".7z" or ".rar" or ".iso" or ".msi" or ".exe" => ("Comprimidos e instaladores", "Investigar uso y procedencia"),
        ".crdownload" or ".part" or ".tmp" or ".download" => ("Temporales o incompletos", "No trasladar; puede estar en uso"),
        _ => ("Otros o desconocidos", "Investigar dependencias; no trasladar automáticamente")
    };
}
