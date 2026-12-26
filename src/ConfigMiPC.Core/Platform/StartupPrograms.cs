using System.IO;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal enum StartupAdvice { Remove, Decide, Keep }
// Offer: se propone también en Inicio, sin marcar.
internal sealed record StartupProgram(string Id, string Name, StartupAdvice Advice, string Why, bool Admin = false, bool Offer = false, StartupEntry? Entry = null);
internal sealed record StartupChange(string Id, string Name, DateTimeOffset Date);

// Todo lo que Windows abre al encender: tu cuenta, el equipo, las carpetas de inicio y las apps de la Tienda.
// Se apaga con la misma marca que usa el Administrador de tareas: no se borra ni se desinstala nada.
internal static class StartupPrograms
{
    private const string Key = "startup-changes", Run = @"Software\Microsoft\Windows\CurrentVersion\Run",
        Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\",
        Store = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    private const string User = "cuenta:", Machine = "equipo:", Machine32 = "equipo32:", Folder = "carpeta:", Common = "carpeta-comun:", App = "tienda:";

    internal static StartupChange[] Journal() => LocalDatabase.Default.Read<StartupChange[]>(Key) ?? [];
    private static RegistryKey Local(bool wide = true) => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, wide ? RegistryView.Registry64 : RegistryView.Registry32);
    private static (bool Admin, string Folder) Mark(string source) => source switch
    {
        Machine => (true, "Run"),
        Machine32 => (true, "Run32"),
        Common => (true, "StartupFolder"),
        Folder => (false, "StartupFolder"),
        _ => throw new InvalidOperationException("Programa de inicio no admitido.")
    };
    private static bool On(string source, string name)
    {
        var (admin, folder) = Mark(source);
        using var machine = admin ? Local() : null;
        using var key = (machine ?? Registry.CurrentUser).OpenSubKey(Approved + folder);
        return key?.GetValue(name) is not byte[] { Length: > 0 } value || (value[0] & 1) == 0;
    }
    internal static StartupProgram Describe(string id, string name, string command, bool admin = false, StartupEntry? entry = null)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase) || command.Contains(w, StringComparison.OrdinalIgnoreCase));
        StartupProgram Make(string label, StartupAdvice advice, string why, bool offer = false) => new(id, label, advice, why, admin, offer, entry);
        if (Has("SecurityHealth", "Windows Defender"))
            return Make("Seguridad de Windows", StartupAdvice.Keep, "Protege tu PC.");
        if (Has("Realtek", "RtkAud", "RtkNGUI"))
            return Make("Sonido (Realtek)", StartupAdvice.Keep, "Hace falta para el sonido.");
        if (Has("Dropbox"))
            return Make("Dropbox", StartupAdvice.Decide, "Déjalo si lo usas para sincronizar archivos.", true);
        if (Has("GoogleDriveFS", "Google Drive"))
            return Make("Google Drive", StartupAdvice.Decide, "Déjalo si lo usas para sincronizar archivos.", true);
        if (Has("OneDrive"))
            return Make("OneDrive", StartupAdvice.Decide, "Déjalo si lo usas para sincronizar archivos.", true);
        if (Has("CrossDevice"))
            return Make("Dispositivos móviles", StartupAdvice.Decide, "Conecta tu celular con el PC. Quítalo si no lo usas.");
        if (Has("YourPhone"))
            return Make("Enlace Móvil", StartupAdvice.Decide, "Conecta tu celular con el PC. Quítalo si no lo usas.");
        if (Has("NVIDIA", "IntelGraphics", "igfx", "Synaptics", "AMDNoiseSuppression", "RadeonSoftware"))
            return Make(name, StartupAdvice.Keep, "Es de tu equipo.");
        return StartupReview.KnownName(entry ?? new(name, command, RegistryValueKind.String)) is { } known
            ? Make(known, StartupAdvice.Remove, "No hace falta que se abra solo.")
            : Make(name, StartupAdvice.Decide, "No lo conozco. Si no sabes qué es, déjalo.");
    }
    // «5319275A.WhatsAppDesktop_cv1g1gvanyjgm» → «WhatsApp Desktop».
    internal static string PackageName(string package)
    {
        var name = package.Split('_')[0];
        name = name[(name.LastIndexOf('.') + 1)..];
        return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
    }
    internal static StartupProgram[] Read()
    {
        var found = StartupReview.Active().Select(e => Describe(User + e.Name, e.Name, e.Command, false, e)).ToList();
        void Source(Action read)
        {
            try
            {
                read();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { System.Diagnostics.Trace.WriteLine("Encendido: " + ex.Message); }
        }
        foreach (var (source, wide) in new[] { (Machine, true), (Machine32, false) })
            Source(() =>
            {
                using var local = Local(wide);
                using var key = local.OpenSubKey(Run);
                foreach (var name in key?.GetValueNames() ?? [])
                    if (name.Length > 0 && key!.GetValue(name) is string command && On(source, name))
                        found.Add(Describe(source + name, name, command, true));
            });
        foreach (var (source, special) in new[] { (Folder, Environment.SpecialFolder.Startup), (Common, Environment.SpecialFolder.CommonStartup) })
            Source(() =>
            {
                var folder = Environment.GetFolderPath(special);
                if (!Directory.Exists(folder))
                    return;
                foreach (var path in Directory.EnumerateFiles(folder))
                {
                    var name = Path.GetFileName(path);
                    if (!name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && On(source, name))
                        found.Add(Describe(source + name, Path.GetFileNameWithoutExtension(name), "", source == Common));
                }
            });
        Source(() =>
        {
            using var apps = Registry.CurrentUser.OpenSubKey(Store);
            foreach (var package in apps?.GetSubKeyNames() ?? [])
            {
                using var app = apps!.OpenSubKey(package);
                foreach (var task in app?.GetSubKeyNames() ?? [])
                {
                    using var state = app!.OpenSubKey(task);
                    // 2 = activado. Lo que fija una directiva de empresa no se toca.
                    if (state?.GetValue("State") is 2)
                        found.Add(Describe(App + package + "\\" + task, PackageName(package), package));
                }
            }
        });
        return found.Where(p => !p.Name.Contains("ConfigMiPC", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Advice).ThenBy(p => p.Name).ToArray();
    }
    private static (string Source, string Name) Split(string id)
    {
        var at = id.IndexOf(':') + 1;
        return (id[..at], id[at..]);
    }
    private static void Write(string id, bool on)
    {
        var (source, name) = Split(id);
        if (source == App)
        {
            using var state = Registry.CurrentUser.OpenSubKey(Store + "\\" + name, true) ?? throw new IOException("Esa app ya no está instalada.");
            state.SetValue("State", on ? 2 : 1, RegistryValueKind.DWord);
            return;
        }
        var (admin, folder) = Mark(source);
        var value = new byte[12];
        value[0] = (byte)(on ? 2 : 3);
        if (!admin)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Approved + folder);
            key.SetValue(name, value, RegistryValueKind.Binary);
            return;
        }
        if (name.Any(c => char.IsControl(c) || c == '"') || name.EndsWith('\\'))
            throw new IOException("Cámbialo desde el Administrador de tareas: su nombre no es normal.");
        Elevated.Run("reg.exe", "add", @"HKLM\" + Approved + folder, "/v", name, "/t", "REG_BINARY", "/d", Convert.ToHexString(value), "/f", "/reg:64");
    }
    internal static void Disable(StartupProgram program)
    {
        if (program.Entry is not null)
        {
            StartupReview.Disable(program.Entry);
            return;
        }
        if (Read().All(p => p.Id != program.Id))
            return;
        // Se anota antes de cambiar nada, para poder devolverlo siempre.
        LocalDatabase.Default.Write(Key, Journal().Where(c => c.Id != program.Id).Prepend(new(program.Id, program.Name, DateTimeOffset.Now)).ToArray());
        try
        {
            Write(program.Id, false);
        }
        catch
        {
            Forget(program.Id);
            throw;
        }
        if (Read().Any(p => p.Id == program.Id))
            throw new IOException("Windows no confirmó el cambio.");
        LocalHistory.Add("Encendido", program.Name, "Ya no se abre solo; se puede devolver");
    }
    internal static void Restore(string id)
    {
        if (Journal().FirstOrDefault(c => c.Id == id) is not { } change)
            return;
        if (Read().All(p => p.Id != id))
            Write(id, true);
        Forget(id);
        LocalHistory.Add("Encendido", change.Name, "Vuelve a abrirse solo");
    }
    private static void Forget(string id) => LocalDatabase.Default.Write(Key, Journal().Where(c => c.Id != id).ToArray());
}
