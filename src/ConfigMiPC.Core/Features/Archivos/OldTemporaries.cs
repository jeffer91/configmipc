using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Temporales del usuario que nadie ha creado ni cambiado en dos semanas, también en subcarpetas.
// Un archivo abierto, protegido o que cambie en el momento se conserva.
internal static class OldTemporaries
{
    internal static readonly TimeSpan Age = TimeSpan.FromDays(14);
    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
    // .net guarda las bibliotecas de aplicaciones portables, incluida esta.
    private static bool Skip(string name) => name.Equals(".net", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ConfigMiPC", StringComparison.OrdinalIgnoreCase);
    private static bool Old(FileSystemInfo item) => DateTime.UtcNow - item.LastWriteTimeUtc > Age && DateTime.UtcNow - item.CreationTimeUtc > Age;

    internal static (string[] Files, long Bytes, bool Partial) Find(CancellationToken token, int maxSeconds = 10)
    {
        var root = Root;
        if (!Directory.Exists(root))
            return ([], 0, false);
        PreferredPaths.CheckDirectory(root);
        var files = new List<string>();
        long bytes = 0;
        var watch = Stopwatch.StartNew();
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(root)]);
        while (pending.TryPop(out var folder))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                RuleStore.AssertAllowed(folder.FullName);
                foreach (var item in folder.EnumerateFileSystemInfos())
                {
                    if (files.Count >= 50000 || watch.Elapsed > TimeSpan.FromSeconds(maxSeconds))
                        return (files.ToArray(), bytes, true);
                    if ((item.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.ReadOnly)) != 0 || Skip(item.Name))
                        continue;
                    if (item is DirectoryInfo child)
                        pending.Push(child);
                    else if (item is FileInfo file && Old(file))
                    {
                        files.Add(file.FullName);
                        bytes += file.Length;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return (files.ToArray(), bytes, false);
    }
    internal static (int Removed, long Bytes, int Kept) Remove(CancellationToken token)
    {
        SafetyGate.RequireRetirement();
        var root = Root + Path.DirectorySeparatorChar;
        int removed = 0, kept = 0;
        long bytes = 0;
        try
        {
            foreach (var path in Find(token, 60).Files)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Fuera de la carpeta de temporales.");
                    // Se abre en exclusiva y se vuelve a comprobar antes de borrar.
                    using var file = MigrationNative.OpenReadLocked(path, true);
                    if (!Old(new FileInfo(path)))
                        throw new IOException("Cambió hace poco.");
                    var size = file.Length;
                    MigrationNative.MarkDelete(file);
                    removed++;
                    bytes += size;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { kept++; }
            }
        }
        finally
        {
            if (removed > 0)
                LocalHistory.Add("Temporales", $"{removed:N0} archivos", $"Borrados con tu permiso · {bytes / 1048576d:N0} MB · {kept:N0} conservados");
        }
        return (removed, bytes, kept);
    }
}
