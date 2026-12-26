using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record SpaceShown(string Text, string Path);
internal sealed record SpaceReport(OneClickItem[] Items, ReviewLine[] Lines, SpaceShown[] Shown);

// Lo que se puede borrar sin perder nada tuyo: cachés de navegadores e instaladores que los programas dejaron guardados.
internal static class SpaceCleaner
{
    internal const string Key = "limpiar:";
    private const long Minimum = 100L * 1048576;
    private static readonly TimeSpan Age = TimeSpan.FromDays(3);
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly (string Process, string Name, string[] Data)[] Browsers = [
        ("msedge", "Edge", ["Microsoft", "Edge", "User Data"]),
        ("brave", "Brave", ["BraveSoftware", "Brave-Browser", "User Data"]),
        ("chrome", "Chrome", ["Google", "Chrome", "User Data"])];
    private static string Nvidia => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA Corporation", "NVIDIA App", "UpdateFramework", "ota-artifacts", "grd");
    private static readonly EnumerationOptions All = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    // Solo carpetas de caché conocidas: nunca contraseñas, favoritos, historial ni sesiones.
    internal static string[] CacheFolders(string userData)
    {
        if (!Directory.Exists(userData))
            return [];
        var profiles = Directory.EnumerateDirectories(userData).Where(p => Path.GetFileName(p) is var name && (name == "Default" || name.StartsWith("Profile ", StringComparison.Ordinal)));
        return profiles.SelectMany(p => new[] { "Cache", "Code Cache", "GPUCache" }.Select(c => Path.Combine(p, c)))
            .Concat(new[] { "ShaderCache", "GrShaderCache" }.Select(c => Path.Combine(userData, c)))
            .Where(p => Directory.Exists(p) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).ToArray();
    }
    private static IEnumerable<FileInfo> Files(string folder) => new DirectoryInfo(folder).EnumerateFiles("*", All);
    private static bool Old(FileSystemInfo item) => DateTime.UtcNow - item.LastWriteTimeUtc > Age && DateTime.UtcNow - item.CreationTimeUtc > Age;
    // Los programas con actualizador guardan ahí la última instalación descargada; si la necesitan, la bajan otra vez.
    internal static FileInfo[] Installers(string local) => Directory.EnumerateDirectories(local, "*-updater").Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
        .SelectMany(d => new[] { d, Path.Combine(d, "pending") }).Where(Directory.Exists).SelectMany(d => new DirectoryInfo(d).EnumerateFiles("*.exe"))
        .Where(f => (f.Attributes & FileAttributes.ReparsePoint) == 0 && Old(f)).ToArray();
    // Cada controlador descargado está en una carpeta con nombre hexadecimal.
    private static DirectoryInfo[] Drivers() => !Directory.Exists(Nvidia) ? [] : new DirectoryInfo(Nvidia).EnumerateDirectories()
        .Where(d => Regex.IsMatch(d.Name, "^[0-9a-f]{16,64}$", RegexOptions.IgnoreCase) && (d.Attributes & FileAttributes.ReparsePoint) == 0 && Old(d)).ToArray();

    internal static OneClickItem[] Find(CancellationToken token)
    {
        var found = new List<OneClickItem>();
        void Try(Func<OneClickItem?> read)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (read() is { } item && item.Bytes >= Minimum)
                    found.Add(item);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine("Limpieza: " + ex.Message); }
        }
        Try(() =>
        {
            var files = Installers(Local);
            var bytes = files.Sum(f => f.Length);
            return new(Key + "instaladores", OneClickKind.Clean, $"Instaladores que ya no hacen falta: {OneClick.SizeText(bytes)}",
                "Los dejaron guardados programas ya instalados. No se desinstala nada. No se puede deshacer.", true, bytes, files.Select(f => f.FullName).ToArray());
        });
        Try(() =>
        {
            var folders = Drivers();
            var bytes = folders.Sum(f => Files(f.FullName).Sum(x => x.Length));
            return new(Key + "nvidia", OneClickKind.Clean, $"Instaladores de NVIDIA guardados: {OneClick.SizeText(bytes)}",
                "Son de controladores ya descargados. Tu gráfica sigue igual. Windows te pedirá permiso. No se puede deshacer.", false, bytes, folders.Select(f => f.FullName).ToArray());
        });
        foreach (var browser in Browsers)
            Try(() =>
            {
                var bytes = CacheFolders(Path.Combine([Local, .. browser.Data])).Sum(f => Files(f).Sum(x => x.Length));
                return new(Key + browser.Process, OneClickKind.Clean, $"Caché de {browser.Name}: {OneClick.SizeText(bytes)}",
                    $"No borra contraseñas, favoritos ni historial. Cierra {browser.Name} antes. Las páginas tardarán algo más la primera vez.", false, bytes);
            });
        return found.ToArray();
    }
    private static bool Running(string process)
    {
        var all = Process.GetProcessesByName(process);
        foreach (var p in all)
            p.Dispose();
        return all.Length > 0;
    }
    internal static (long Bytes, int Kept) Clean(string id, CancellationToken token)
    {
        SafetyGate.RequireRetirement();
        long bytes = 0;
        int kept = 0;
        void Delete(FileInfo file)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var size = file.Length;
                file.Delete();
                bytes += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { kept++; }
        }
        if (id == "instaladores")
            foreach (var file in Installers(Local))
                Delete(file);
        else if (id == "nvidia")
        {
            if (Running("NVIDIA App"))
                throw new IOException("Cierra la NVIDIA App y vuelve a intentarlo.");
            var folders = Drivers();
            var before = folders.Sum(f => Files(f.FullName).Sum(x => x.Length));
            if (folders.Length > 0)
                Elevated.Run("cmd.exe", ["/d", "/c", "rd", "/s", "/q", .. folders.Select(f => f.FullName)]);
            bytes = before - folders.Where(f => Directory.Exists(f.FullName)).Sum(f => Files(f.FullName).Sum(x => x.Length));
        }
        else if (Browsers.FirstOrDefault(b => b.Process == id) is { Process: not null } browser)
        {
            if (Running(browser.Process))
                throw new IOException($"{browser.Name} sigue abierto. Ciérralo y vuelve a intentarlo.");
            foreach (var folder in CacheFolders(Path.Combine([Local, .. browser.Data])))
                foreach (var file in Files(folder).ToArray())
                    Delete(file);
        }
        else
            throw new InvalidOperationException("Limpieza no admitida.");
        return (bytes, kept);
    }
    // Archivos grandes que recibiste dentro de una app: se muestran, no se tocan.
    internal static SpaceShown[] Received(SystemDiskAnalysis analysis) => analysis.LargestFiles.Where(f => f.Bytes >= 200L * 1048576 && f.Path.Contains(@"\Packages\", StringComparison.OrdinalIgnoreCase) &&
        f.Path.Contains("WhatsApp", StringComparison.OrdinalIgnoreCase) && f.Path.Contains(@"\transfers\", StringComparison.OrdinalIgnoreCase)).Take(3)
        .Select(f => new SpaceShown($"Te llegó por WhatsApp: {Path.GetFileName(f.Path)} ({OneClick.SizeText(f.Bytes)})", f.Path)).ToArray();
}
