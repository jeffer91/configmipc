using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record CacheSample(string Application, string Path, long Bytes, int Files, bool Partial)
{
    public double MB => Math.Round(Bytes / 1048576d, 2);
}
internal static class CacheInventory
{
    // Fixed, narrowly scoped paths; no cache deletion or app data relocation.
    internal static CacheSample[] Read(CancellationToken token)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var candidates = new List<(string Name, string Path)>{
            ("Brave (perfil Default)",Path.Combine(local,"BraveSoftware","Brave-Browser","User Data","Default","Cache")),
            ("Brave (Code Cache)",Path.Combine(local,"BraveSoftware","Brave-Browser","User Data","Default","Code Cache")),
            ("VS Code",Path.Combine(roaming,"Code","Cache")),
            ("VS Code (CachedData)",Path.Combine(roaming,"Code","CachedData")),
            ("npm (ubicación predeterminada)",Path.Combine(local,"npm-cache")),
            ("pip (ubicación predeterminada)",Path.Combine(local,"pip","Cache")),
            ("NVIDIA (DXCache)",Path.Combine(local,"NVIDIA","DXCache")),
            ("NVIDIA (GLCache)",Path.Combine(local,"NVIDIA","GLCache")),
            ("uv (predeterminado)",Path.Combine(local,"uv","cache")),
            ("NuGet HTTP (predeterminado)",Path.Combine(local,"NuGet","v3-cache")),
            ("NuGet temporales (ruta usual)",Path.Combine(Path.GetTempPath(),"NuGetScratch")),
            ("Temporales locales del usuario",Path.Combine(local,"Temp"))
        };
        try
        {
            var target = PreferredPaths.Target();
            foreach (var tool in CacheService.Tools)
                candidates.Add((tool + " (destino preferido)", Path.Combine(target.Root, CacheService.Relative(tool))));
        }
        catch (IOException) { }
        // No enumerate arbitrary paths; sample a bounded number of own temporary directory names.
        try
        {
            var target = PreferredPaths.Target();
            foreach (var dir in Directory.EnumerateDirectories(target.Root, "ConfigMiPC-Temp-*", SearchOption.TopDirectoryOnly).Take(12))
                candidates.Add(("Temporales de instaladores ConfigMiPC (revisión)", dir));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        var results = new List<CacheSample>();
        var global = Stopwatch.StartNew();
        foreach (var (name, path) in candidates.DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (global.ElapsedMilliseconds >= 12000 || GamingSession.KnownGameOrRecordingRunning())
            {
                results.Add(new("Revisión interrumpida: quedan rutas sin medir", path, 0, 0, true));
                break;
            }
            if (!Directory.Exists(path))
                continue;
            var watch = Stopwatch.StartNew();
            var pending = new Stack<string>();
            pending.Push(path);
            int files = 0, entries = 0;
            long bytes = 0;
            bool partial = false;
            // Reject links and offline/encrypted content, including ancestors.
            bool Safe(string p)
            {
                for (DirectoryInfo? d = new DirectoryInfo(p); d is not null; d = d.Parent)
                {
                    if (!d.Exists || (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted)) != 0)
                        return false;
                }
                return true;
            }
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                if (entries >= 2500 || watch.ElapsedMilliseconds >= 1200 || global.ElapsedMilliseconds >= 12000)
                {
                    partial = true;
                    break;
                }
                var dir = pending.Pop();
                try
                {
                    if (!Safe(dir))
                    {
                        partial = true;
                        continue;
                    }
                    foreach (var p in Directory.EnumerateFileSystemEntries(dir))
                    {
                        token.ThrowIfCancellationRequested();
                        if (++entries > 2500 || watch.ElapsedMilliseconds >= 1200 || global.ElapsedMilliseconds >= 12000)
                        {
                            partial = true;
                            break;
                        }
                        try
                        {
                            var attr = File.GetAttributes(p);
                            if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted | FileAttributes.System)) != 0)
                            {
                                partial = true;
                                continue;
                            }
                            if ((attr & FileAttributes.Directory) != 0)
                                pending.Push(p);
                            else
                            {
                                bytes += new FileInfo(p).Length;
                                files++;
                            }
                        }
                        catch (IOException) { partial = true; }
                        catch (UnauthorizedAccessException) { partial = true; }
                    }
                }
                catch (IOException) { partial = true; }
                catch (UnauthorizedAccessException) { partial = true; }
            }
            results.Add(new(name, path, bytes, files, partial));
        }
        return results.ToArray();
    }
}
