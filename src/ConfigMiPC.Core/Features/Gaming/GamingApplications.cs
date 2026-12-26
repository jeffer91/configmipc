using System.Diagnostics;
namespace ConfigMiPC.Modules;

internal sealed record GamingApplication(string Name, int Id, long Started, long MemoryMB);
internal static class GamingApplications
{
    // Deliberately limited to known interactive secondary applications, never services or launchers.
    private static readonly string[] Names = ["Telegram", "WhatsApp", "GitHubDesktop", "brave", "Code", "Claude", "ChatGPT", "FoxitPDFReader"];
    internal static bool Supported(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);
    internal static bool SameProcess(GamingApplication a, GamingApplication b) => a.Id == b.Id && a.Started == b.Started && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
    internal static GamingApplication[] Read()
    {
        var rows = new List<GamingApplication>();
        foreach (var name in Names)
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero && !p.HasExited)
                            rows.Add(new(p.ProcessName, p.Id, p.StartTime.ToUniversalTime().Ticks, p.WorkingSet64 / 1048576));
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        return rows.OrderByDescending(x => x.MemoryMB).ToArray();
    }
    internal static string VerifyExit(GamingApplication selected)
    {
        try
        {
            using var p = Process.GetProcessById(selected.Id);
            if (p.HasExited || p.StartTime.ToUniversalTime().Ticks != selected.Started)
                return "Proceso original finalizado";
            if (!string.Equals(p.ProcessName, selected.Name, StringComparison.OrdinalIgnoreCase))
                return "Identidad no confirmada";
            return "Proceso original sigue activo; puede estar guardando trabajo o en segundo plano";
        }
        catch (ArgumentException) { return "Proceso original finalizado"; }
        catch (InvalidOperationException) { return "Estado no confirmado"; }
        catch (System.ComponentModel.Win32Exception) { return "Estado no accesible"; }
    }
    // Programas abiertos que suelen pesar, sumando todos sus procesos. Nunca servicios, lanzadores ni el juego.
    private static readonly (string Process, string Name)[] Heavy = [("chrome", "Google Chrome"), ("msedge", "Microsoft Edge"), ("brave", "Brave"), ("firefox", "Firefox"),
        ("opera", "Opera"), ("Code", "VS Code"), ("Claude", "Claude"), ("ChatGPT", "ChatGPT"), ("WhatsApp", "WhatsApp"), ("Telegram", "Telegram"),
        ("Spotify", "Spotify"), ("GitHubDesktop", "GitHub Desktop"), ("FoxitPDFReader", "Foxit PDF"), ("ms-teams", "Teams"), ("WINWORD", "Word"), ("EXCEL", "Excel"),
        ("POWERPNT", "PowerPoint")];
    // Lo que pertenece a Windows no se cierra: suele calmarse solo.
    private static readonly Dictionary<string, string> OwnedByWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MsMpEng"] = "el antivirus de Windows", ["SearchIndexer"] = "la búsqueda de Windows", ["SearchProtocolHost"] = "la búsqueda de Windows", ["System"] = "Windows", ["dwm"] = "Windows",
        ["svchost"] = "los servicios de Windows", ["TiWorker"] = "Windows Update", ["TrustedInstaller"] = "Windows Update", ["explorer"] = "el Explorador", ["Registry"] = "Windows",
        ["WmiPrvSE"] = "Windows", ["csrss"] = "Windows", ["audiodg"] = "el sonido de Windows", ["CompatTelRunner"] = "Windows", ["Memory Compression"] = "Windows"
    };
    internal static bool Known(string process) => Heavy.Any(h => string.Equals(h.Process, process, StringComparison.OrdinalIgnoreCase));
    internal static bool FromWindows(string process) => OwnedByWindows.ContainsKey(process);
    // El antitrampas forma parte del juego: nunca se aconseja cerrarlo.
    internal static bool AntiCheat(string process) => process.Contains("AntiCheat", StringComparison.OrdinalIgnoreCase) || process.StartsWith("BEService", StringComparison.OrdinalIgnoreCase);
    internal static string Friendly(string process) => AntiCheat(process) ? "el antitrampas del juego" : OwnedByWindows.TryGetValue(process, out var own) ? own :
        Heavy.FirstOrDefault(h => string.Equals(h.Process, process, StringComparison.OrdinalIgnoreCase)).Name ?? process;
    internal static (string Process, string Name, long MemoryMB)[] Closable()
    {
        var rows = new List<(string, string, long)>();
        foreach (var (process, name) in Heavy)
        {
            long bytes = 0;
            bool window = false;
            foreach (var p in Process.GetProcessesByName(process))
            {
                using (p)
                {
                    try
                    {
                        bytes += p.WorkingSet64;
                        window |= p.MainWindowHandle != IntPtr.Zero;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            if (window)
                rows.Add((process, name, bytes / 1048576));
        }
        return rows.OrderByDescending(x => x.Item3).ToArray();
    }
    // Pide el cierre normal, como pulsar la X: el programa puede preguntar si guardas. Nunca se fuerza.
    internal static bool AskToClose(string process)
    {
        if (!Heavy.Any(h => h.Process == process))
            throw new InvalidOperationException("Programa no admitido.");
        bool asked = false;
        foreach (var p in Process.GetProcessesByName(process))
        {
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle != IntPtr.Zero)
                        asked |= p.CloseMainWindow();
                }
                catch (InvalidOperationException) { }
            }
        }
        LocalHistory.Add("Modo juego", process, asked ? "Cierre normal solicitado por ti" : "No tenía una ventana que cerrar");
        return asked;
    }
}
