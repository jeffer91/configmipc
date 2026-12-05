using System.IO;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record ResidueCandidate(string Kind, string Location, string Evidence, long? Bytes = null);
internal static class ResidueReview
{
    internal static ResidueCandidate[] Scan(GuardianApp app, CancellationToken token)
    {
        var result = new List<ResidueCandidate>();
        if (!string.IsNullOrWhiteSpace(app.Location) && Path.IsPathFullyQualified(app.Location))
        {
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(app.Location));
            if (!string.Equals(path, Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase) && Directory.Exists(path))
                result.Add(new("Instalación restante", path, "Ubicación declarada; puede contener datos personales o componentes compartidos"));
        }
        var name = app.Name.Trim();
        if (name.Length >= 3 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != "..")
        {
            foreach (var folder in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData })
            {
                token.ThrowIfCancellationRequested();
                var root = Environment.GetFolderPath(folder);
                if (string.IsNullOrWhiteSpace(root))
                    continue;
                var path = Path.Combine(root, name);
                if (Directory.Exists(path))
                    result.Add(new("Carpeta", path, "Coincidencia exacta de nombre; propiedad no verificada"));
            }
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var root = RegistryKey.OpenBaseKey(hive, view);
                        using var key = root.OpenSubKey(@"SOFTWARE\" + name);
                        if (key is not null)
                            result.Add(new("Registro", $"{hive} ({view})\\SOFTWARE\\{name}", "Coincidencia exacta de nombre; propiedad no verificada"));
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
        }
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    foreach (var subpath in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce" })
                    {
                        using var key = root.OpenSubKey(subpath);
                        if (key is null)
                            continue;
                        foreach (var value in key.GetValueNames().Take(500))
                        {
                            token.ThrowIfCancellationRequested();
                            if (ReferencesInstall(key.GetValue(value)?.ToString(), app.Location))
                                result.Add(new("Inicio automático", $"{hive} ({view})\\{subpath} : {value}", "Ruta declarada en comando; propiedad no verificada"));
                        }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
        using (var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
            if (services is not null)
                foreach (var id in services.GetSubKeyNames().Take(5000))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var service = services.OpenSubKey(id);
                        if (ReferencesInstall(service?.GetValue("ImagePath")?.ToString(), app.Location))
                            result.Add(new("Servicio", id, "Ruta declarada en ImagePath; propiedad no verificada"));
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (System.Security.SecurityException) { }
                }
        ScanTasks(app, result, token);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        return result.Distinct().Take(200).Select(r => r.Kind is "Carpeta" or "Instalación restante" ? r with { Bytes = Measure(r.Location, watch, token) } : r).ToArray();
    }
    private static long? Measure(string root, System.Diagnostics.Stopwatch watch, CancellationToken token)
    {
        long bytes = 0;
        int count = 0;
        try
        {
            ConfigMiPC.Core.PreferredPaths.CheckDirectory(root);
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                if (watch.ElapsedMilliseconds > 2000 || ++count > 2000)
                    return null;
                var path = pending.Pop();
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    return null;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    foreach (var child in Directory.EnumerateFileSystemEntries(path))
                    {
                        token.ThrowIfCancellationRequested();
                        if (pending.Count + count >= 2000 || watch.ElapsedMilliseconds > 2000)
                            return null;
                        pending.Push(child);
                    }
                }
                else
                    bytes = checked(bytes + new FileInfo(path).Length);
            }
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException) { return null; }
    }
    private static void ScanTasks(GuardianApp app, List<ResidueCandidate> result, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(app.Location))
            return;
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null)
                return;
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            var pending = new Queue<object>();
            pending.Enqueue(service.GetFolder("\\"));
            int folders = 0, tasks = 0;
            while (pending.Count > 0 && folders++ < 100 && tasks < 1000)
            {
                token.ThrowIfCancellationRequested();
                dynamic folder = pending.Dequeue();
                foreach (dynamic task in folder.GetTasks(1))
                {
                    token.ThrowIfCancellationRequested();
                    if (++tasks > 1000)
                        break;
                    foreach (dynamic action in task.Definition.Actions)
                    {
                        if ((int)action.Type == 0 && ReferencesInstall((string)action.Path, app.Location))
                        {
                            result.Add(new("Tarea programada", (string)task.Path, "Ruta del ejecutable; propiedad no verificada"));
                            break;
                        }
                    }
                }
                foreach (dynamic child in folder.GetFolders(0))
                {
                    if (pending.Count >= 100)
                        break;
                    pending.Enqueue((object)child);
                }
            }
        }
        catch (System.Runtime.InteropServices.COMException) { }
        catch (UnauthorizedAccessException) { }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }

    }
    internal static bool ReferencesInstall(string? command, string? location)
    {
        if (string.IsNullOrWhiteSpace(command) || string.IsNullOrWhiteSpace(location) || !Path.IsPathFullyQualified(location))
            return false;
        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
            if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
                return false;
            var expanded = Environment.ExpandEnvironmentVariables(command.Trim()).TrimStart('"');
            return expanded.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
    }
}
