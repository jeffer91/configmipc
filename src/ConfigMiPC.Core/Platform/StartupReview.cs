using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record StartupEntry(string Name, string Command, RegistryValueKind Kind);
internal sealed record StartupBackup(StartupEntry Entry, DateTimeOffset Date, string State);
internal static class StartupReview
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static StartupEntry[] Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key is null)
            return [];
        return key.GetValueNames().Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => ReadEntry(key, n)).OfType<StartupEntry>().ToArray();
    }
    private static StartupEntry? ReadEntry(RegistryKey key, string name)
    {
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not string command)
            return null;
        var kind = key.GetValueKind(name);
        return kind is RegistryValueKind.String or RegistryValueKind.ExpandString ? new(name, command, kind) : null;
    }
    internal static StartupBackup[] History() => LocalDatabase.Default.Read<StartupBackup[]>("startup-backups") ?? [];
    private static void Save(StartupBackup item) => LocalDatabase.Default.Write("startup-backups", History().Where(x => !string.Equals(x.Entry.Name, item.Entry.Name, StringComparison.OrdinalIgnoreCase)).Prepend(item).ToArray());
    internal static void Disable(StartupEntry entry)
    {
        if (entry.Name.Contains("ConfigMiPC", StringComparison.OrdinalIgnoreCase) || entry.Command.Contains("ConfigMiPC", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Gestiona Guardian desde sus propios ajustes.");
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, true) ?? throw new InvalidOperationException("Inicio no disponible.");
        if (ReadEntry(key, entry.Name) != entry)
            throw new InvalidOperationException("La entrada cambió. Actualiza.");
        if (History().Any(x => string.Equals(x.Entry.Name, entry.Name, StringComparison.OrdinalIgnoreCase) && x.State != "Restaurado"))
            throw new InvalidOperationException("Existe una copia pendiente; revisa el historial.");
        var backup = new StartupBackup(entry, DateTimeOffset.Now, "Copia previa");
        Save(backup);
        key.DeleteValue(entry.Name, true);
        if (key.GetValueNames().Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("No se confirmó el retiro.");
        Save(backup with
        {
            State = "Deshabilitado"
        });
    }
    internal static void Restore(StartupBackup backup)
    {
        if (backup.State == "Restaurado" || !History().Contains(backup))
            throw new InvalidOperationException("Copia no vigente.");
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (key.GetValueNames().Contains(backup.Entry.Name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ya existe una entrada con ese nombre; no se sobrescribe.");
        key.SetValue(backup.Entry.Name, backup.Entry.Command, backup.Entry.Kind);
        if (ReadEntry(key, backup.Entry.Name) != backup.Entry)
            throw new InvalidOperationException("No se confirmó la restauración.");
        Save(backup with
        {
            State = "Restaurado"
        });
    }
}
