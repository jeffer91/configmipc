using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal static class GuardianInventory
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    internal static GuardianApp[] Read(CancellationToken token)
    {
        var apps = new Dictionary<string, GuardianApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(Uninstall);
                if (key is null)
                    continue;
                foreach (var id in key.GetSubKeyNames())
                {
                    token.ThrowIfCancellationRequested();
                    using var sub = key.OpenSubKey(id);
                    if (sub?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name))
                        continue;
                    var version = sub.GetValue("DisplayVersion")?.ToString() ?? "";
                    var location = sub.GetValue("InstallLocation")?.ToString() ?? "";
                    var identity = $"{hive}|{id}|{name}";
                    var hint = sub.GetValue("DisplayIcon")?.ToString() ?? "";
                    apps[identity] = new(identity, name, version, location, hint);
                    if (apps.Count > 5000)
                        throw new InvalidOperationException("Inventario supera el límite de 5.000 entradas.");
                }
            }
        return apps.Values.OrderBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
