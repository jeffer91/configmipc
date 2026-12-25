using System.Security.Principal;
using System.Windows;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

public partial class App : System.Windows.Application
{
    private Mutex? uiMutex;
    private bool ownsUi;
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
            if (!e.Args.Contains("--verify-ui"))
                System.Windows.MessageBox.Show("ConfigMiPC ya está abierto en esta sesión.", "ConfigMiPC");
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
        MainWindow = new MainWindow();
        MainWindow.Show();
        try
        {
            // A development build must not start Guardian from src/ConfigMiPC/bin: it would lock the next `npm start` build.
            if (!ConfigMiPC.Core.BuildChannel.IsDevelopment && GuardianStore.Settings().Enabled)
                GuardianStore.Launch(true);
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Guardian: " + ex.Message); }
        if (e.Args.Contains("--updated", StringComparer.Ordinal))
            System.Windows.MessageBox.Show(MainWindow, "Actualización instalada. Se abrió el ejecutable principal.", "ConfigMiPC");
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsUi)
            uiMutex?.ReleaseMutex();
        uiMutex?.Dispose();
        base.OnExit(e);
    }
}
