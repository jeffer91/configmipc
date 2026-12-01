using System.Windows;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public partial class App : System.Windows.Application
{
    private GuardianHost? guardian;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--guardian", StringComparer.Ordinal))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            guardian = new GuardianHost(this);
            guardian.Start();
            return;
        }
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        guardian?.Dispose();
        base.OnExit(e);
    }
}
