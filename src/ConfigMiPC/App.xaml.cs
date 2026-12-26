using System.Security.Principal;
using System.Windows;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public partial class App : System.Windows.Application
{
    private Mutex? uiMutex;
    private bool ownsUi;
    private readonly List<(EventWaitHandle Signal, RegisteredWaitHandle Wait)> signals = [];
    private static readonly string[] Pages = ["inicio", "espacio", "juegos", "programas"];
    private static string SignalName(string sid, string page) => $@"Local\ConfigMiPC.Open.{page}.{sid}";
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 && e.Args[0] == "--apply-update")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                PortableUpdater.Apply(e.Args);
                Shutdown(0);
            }
            catch (Exception ex) { System.Windows.MessageBox.Show("No se completó la actualización. Conserva o vuelve a abrir el ejecutable anterior.\n" + ex.Message, "ConfigMiPC"); Shutdown(1); }
            return;
        }
        if (!e.Args.Contains("--verify-ui", StringComparer.Ordinal) && !string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase))
        {
            System.Windows.MessageBox.Show("Este es un ejecutable temporal o renombrado. Abre ConfigMiPC.exe o Abrir-ConfigMiPC.cmd en la carpeta principal. No se ha modificado ningún archivo.", "ConfigMiPC");
            Shutdown(1);
            return;
        }
        var sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("Cuenta no identificada.");
        uiMutex = new Mutex(false, @"Local\ConfigMiPC.UI." + sid);
        try
        {
            ownsUi = uiMutex.WaitOne(0);
        }
        catch (AbandonedMutexException) { ownsUi = true; }
        if (!ownsUi)
        {
            // Ya está abierto: se trae esa ventana al frente en lugar de mostrar un aviso.
            if (!e.Args.Contains("--verify-ui"))
            {
                using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName(sid, Page(e.Args) ?? "inicio"));
                signal.Set();
            }
            Shutdown(e.Args.Contains("--verify-ui") ? 1 : 0);
            return;
        }
        if (e.Args.Contains("--verify-ui", StringComparer.Ordinal))
        {
            // CI only: navigate all screens without clicking mutation buttons.
            try
            {
                var window = new MainWindow();
                window.VerifyNavigation();
                Shutdown(0);
            }
            catch (Exception ex) { EntryPoint.WriteErrorLog(ex); Shutdown(1); }
            return;
        }
        // Un fallo inesperado queda registrado y se explica; la ventana no desaparece sin más.
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { if (x.ExceptionObject is Exception ex) EntryPoint.WriteErrorLog(ex); };
        var verify = e.Args.FirstOrDefault(a => a.StartsWith("--verify-clicks=", StringComparison.Ordinal));
        if (verify is null)
            DispatcherUnhandledException += (_, x) =>
            {
                EntryPoint.WriteErrorLog(x.Exception);
                x.Handled = true;
                System.Windows.MessageBox.Show("Algo falló y no se completó. La app sigue abierta.\n\n" + x.Exception.Message, "ConfigMiPC");
            };
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        if (verify is not null)
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await main.VerifyClicks(verify["--verify-clicks=".Length..]);
                    Shutdown(0);
                }
                catch (Exception ex) { EntryPoint.WriteErrorLog(ex); Shutdown(1); }
            });
            return;
        }
        if (Page(e.Args) is string first)
            main.OpenPage(first);
        foreach (var page in Pages)
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName(sid, page));
            signals.Add((signal, ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => Dispatcher.BeginInvoke(() => main.OpenPage(page)), null, -1, false)));
        }
        try
        {
            // A development build must not start Guardian from src/ConfigMiPC/bin: it would lock the next `npm start` build.
            if (!ConfigMiPC.Core.BuildChannel.IsDevelopment && (GuardianStore.ResumeAfterUpdate() || GuardianStore.Settings().Enabled))
                GuardianStore.Launch(true);
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Guardian: " + ex.Message); }
        if (e.Args.Contains("--updated", StringComparer.Ordinal))
            System.Windows.MessageBox.Show(MainWindow, "ConfigMiPC se actualizó correctamente.", "ConfigMiPC");
    }
    private static string? Page(string[] args) => Pages.FirstOrDefault(p => args.Contains("--open=" + p, StringComparer.Ordinal));
    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var (signal, wait) in signals)
        {
            wait.Unregister(null);
            signal.Dispose();
        }
        if (ownsUi)
            uiMutex?.ReleaseMutex();
        uiMutex?.Dispose();
        base.OnExit(e);
    }
}
