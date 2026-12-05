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
    internal static string RequestClose(GamingApplication selected) => RequestCloseCore(selected).Message;
    internal static (bool Requested, string Message) RequestCloseCore(GamingApplication selected)
    {
        var session = GamingSession.Current();
        if (session is null || GamingSession.Probe(session.Game) != GamingSession.IdentityStatus.Active)
            throw new InvalidOperationException("Autoriza una sesión Gaming activa.");
        if (!Names.Contains(selected.Name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Aplicación no admitida.");
        using var p = Process.GetProcessById(selected.Id);
        if (p.HasExited || p.StartTime.ToUniversalTime().Ticks != selected.Started || !string.Equals(p.ProcessName, selected.Name, StringComparison.OrdinalIgnoreCase) || p.MainWindowHandle == IntPtr.Zero)
            throw new InvalidOperationException("El proceso cambió; actualiza la lista.");
        LocalHistory.Add("Gaming", selected.Name, "Cierre normal autorizado; solicitud pendiente");
        var closure = GamingClosureJournal.Begin(session.Game, selected);
        bool requested = p.CloseMainWindow();
        GamingClosureJournal.Update(closure, requested);
        var result = requested ? "Solicitud de cierre enviada; comprueba si hay documentos pendientes." : "No se pudo solicitar el cierre normal.";
        LocalHistory.Add("Gaming", selected.Name, result);
        return (requested, result);
    }
}
