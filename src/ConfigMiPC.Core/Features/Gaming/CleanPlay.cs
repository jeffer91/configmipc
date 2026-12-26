using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ClosedApp(string Process, string Target);
// Jugar limpio: al abrir un juego pide cerrar los programas que elegiste, y al terminar los vuelve a abrir.
internal static class CleanPlay
{
    private const string ChoiceKey = "clean-play", ClosedKey = "clean-play-closed";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    private static volatile bool waiting = true;

    internal static string[] Chosen() => LocalDatabase.Default.Read<string[]>(ChoiceKey) ?? [];
    internal static void Choose(IEnumerable<string> processes) => LocalDatabase.Default.Write(ChoiceKey, processes.Where(GamingApplications.Known).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    internal static ClosedApp[] Closed() => LocalDatabase.Default.Read<ClosedApp[]>(ClosedKey) ?? [];

    // Cómo volver a abrirlo: la ruta del programa o, si es de la Tienda, su identificador.
    private static string? Target(string process)
    {
        foreach (var p in Process.GetProcessesByName(process))
            using (p)
            {
                try
                {
                    if (p.MainWindowHandle == IntPtr.Zero)
                        continue;
                    var length = 512;
                    var id = new StringBuilder(length);
                    if (GetApplicationUserModelId(p.Handle, ref length, id) == 0 && id.ToString().Contains('!'))
                        return @"shell:AppsFolder\" + id;
                    return ProcessTable.PathOf(p.Id);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        return null;
    }
    internal static void Start()
    {
        var chosen = Chosen();
        if (chosen.Length == 0)
            return;
        var closed = new List<ClosedApp>();
        foreach (var app in GamingApplications.Closable().Where(a => chosen.Contains(a.Process, StringComparer.OrdinalIgnoreCase)))
        {
            // Con npm start la app vive en el terminal de VS Code: cerrarlo la cerraría también.
            if (BuildChannel.IsDevelopment && app.Process == "Code" || Target(app.Process) is not { } target)
                continue;
            if (GamingApplications.AskToClose(app.Process))
                closed.Add(new(app.Process, target));
        }
        if (closed.Count == 0)
            return;
        LocalDatabase.Default.Write(ClosedKey, closed.Concat(Closed()).DistinctBy(c => c.Process).ToArray());
        waiting = true;
    }
    // Solo reabre lo que cerró esta app y ya no está abierto.
    internal static bool Waiting => waiting;
    internal static int End()
    {
        if (!waiting)
            return 0;
        waiting = false;
        var closed = Closed();
        if (closed.Length == 0)
            return 0;
        LocalDatabase.Default.Write(ClosedKey, Array.Empty<ClosedApp>());
        var open = GamingApplications.Closable().Select(a => a.Process).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        foreach (var app in closed.Where(c => !open.Contains(c.Process)))
            try
            {
                var store = app.Target.StartsWith(@"shell:AppsFolder\", StringComparison.Ordinal);
                if (!store && !(Path.IsPathFullyQualified(app.Target) && File.Exists(app.Target) &&
                    string.Equals(Path.GetFileNameWithoutExtension(app.Target), app.Process, StringComparison.OrdinalIgnoreCase)))
                    continue;
                using var started = store ? Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), app.Target)
                    : Process.Start(new ProcessStartInfo(app.Target) { UseShellExecute = true });
                count++;
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException) { Trace.WriteLine("Jugar limpio: " + ex.Message); }
        if (count > 0)
            LocalHistory.Add("Hecho", "Jugar limpio", count == 1 ? "Volví a abrir 1 programa al terminar el juego." : $"Volví a abrir {count} programas al terminar el juego.");
        return count;
    }
}
