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
    // Programas conocidos que no necesitan abrirse solos. Antivirus, controladores, copias en la nube y lo desconocido no se proponen.
    private static readonly (string Token, string Name)[] Known = [("discord", "Discord"), ("spotify", "Spotify"), ("steam", "Steam"),
        ("epicgameslauncher", "Epic Games"), ("eadesktop", "EA app"), ("eadm", "EA app"), ("telegram", "Telegram"), ("whatsapp", "WhatsApp"), ("skype", "Skype"),
        ("teams", "Teams"), ("opera", "Opera"), ("googlechromeautolaunch", "Google Chrome"), ("microsoftedgeautolaunch", "Microsoft Edge"), ("brave", "Brave"),
        ("utorrent", "uTorrent"), ("bittorrent", "BitTorrent"), ("zoom", "Zoom"), ("githubdesktop", "GitHub Desktop"), ("riotclient", "Riot Client"),
        ("battle.net", "Battle.net"), ("gogalaxy", "GOG Galaxy"), ("ubisoft", "Ubisoft Connect"), ("creative cloud", "Adobe Creative Cloud"), ("itunes", "iTunes"),
        ("canva", "Canva"), ("notion", "Notion"), ("chatgpt", "ChatGPT"), ("claude", "Claude")];
    internal static string? KnownName(StartupEntry entry)
    {
        // Solo el nombre de la entrada y del ejecutable: una carpeta con un nombre parecido no cuenta.
        var command = entry.Command.TrimStart('"');
        var end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        var file = (end < 0 ? command : command[..end]).Split('\\', '/')[^1];
        // El nombre conocido debe empezar palabra: «eadm» no coincide con «ThreadManager».
        static bool Word(string text, string token)
        {
            var at = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            return at == 0 || at > 0 && !char.IsLetterOrDigit(text[at - 1]);
        }
        return Known.FirstOrDefault(k => Word(entry.Name, k.Token) || Word(file, k.Token)).Name;
    }
    // El Administrador de tareas marca como deshabilitada una entrada sin borrarla.
    private static bool OffInWindows(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        return key?.GetValue(name) is byte[] { Length: > 0 } value && (value[0] & 1) == 1;
    }
    internal static StartupEntry[] Active() => Read().Where(e => !OffInWindows(e.Name) &&
        !e.Name.Contains("ConfigMiPC", StringComparison.OrdinalIgnoreCase) && !e.Command.Contains("ConfigMiPC", StringComparison.OrdinalIgnoreCase)).ToArray();
    internal static (StartupEntry Entry, string Name)[] Optional()
    {
        var pending = History().Where(b => b.State != "Restaurado").Select(b => b.Entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Active().Where(e => !pending.Contains(e.Name)).Select(e => (Entry: e, Name: KnownName(e))).Where(x => x.Name is not null)
            .Select(x => (x.Entry, x.Name!)).ToArray();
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
