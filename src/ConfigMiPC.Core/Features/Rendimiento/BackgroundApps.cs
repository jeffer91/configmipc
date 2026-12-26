using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

// Navegadores que siguen trabajando después de cerrarlos. Se usa la directiva oficial de cada navegador y se puede quitar.
internal static class BackgroundApps
{
    internal const string Id = "fondo:";
    private static readonly (string Process, string Name, string Key, string[] Values)[] Browsers = [
        ("msedge", "Edge", @"SOFTWARE\Policies\Microsoft\Edge", ["BackgroundModeEnabled", "StartupBoostEnabled"]),
        ("brave", "Brave", @"SOFTWARE\Policies\BraveSoftware\Brave", ["BackgroundModeEnabled"]),
        ("chrome", "Chrome", @"SOFTWARE\Policies\Google\Chrome", ["BackgroundModeEnabled"])];
    internal static string Name(string process) => Browsers.First(b => b.Process == process).Name;
    private static object? Read(string key, string value)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var policy = machine.OpenSubKey(key);
        return policy?.GetValue(value);
    }
    // Abierto sin ninguna ventana y sin una decisión previa tuya o de una empresa.
    internal static string[] Hidden()
    {
        var found = new List<string>();
        foreach (var browser in Browsers)
        {
            var all = Process.GetProcessesByName(browser.Process);
            bool window = false;
            foreach (var p in all)
                using (p)
                    try
                    {
                        window |= p.MainWindowHandle != IntPtr.Zero;
                    }
                    catch (InvalidOperationException) { }
            if (all.Length > 0 && !window && browser.Values.All(v => Read(browser.Key, v) is null))
                found.Add(browser.Process);
        }
        return found.ToArray();
    }
    internal static void Set(string process, bool quiet)
    {
        var browser = Browsers.First(b => b.Process == process);
        // Texto fijo, sin nada escrito por el usuario: una sola pregunta de Windows para todos los valores.
        var command = new List<string> { "/d", "/c" };
        foreach (var value in browser.Values)
        {
            if (command.Count > 2)
                command.Add("&&");
            command.AddRange(quiet ? ["reg", "add", @"HKLM\" + browser.Key, "/v", value, "/t", "REG_DWORD", "/d", "0", "/f", "/reg:64"]
                : ["reg", "delete", @"HKLM\" + browser.Key, "/v", value, "/f", "/reg:64"]);
        }
        Elevated.Run("cmd.exe", command.ToArray());
        if (browser.Values.Any(v => quiet ? Read(browser.Key, v) is not 0 : Read(browser.Key, v) is not null))
            throw new IOException("Windows no confirmó el cambio.");
    }
}
