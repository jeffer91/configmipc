using System.Runtime.CompilerServices;

using Forms = System.Windows.Forms;
namespace ConfigMiPC;

internal static class EntryPoint
{
    [STAThread]
    internal static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            try
            {
                var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
                System.IO.Directory.CreateDirectory(folder);
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "startup-error.log"), DateTimeOffset.Now.ToString("O") + Environment.NewLine + ex);
            }
            catch { }
            if (!args.Contains("--guardian", StringComparer.Ordinal) && !args.Contains("--verify-ui", StringComparer.Ordinal) && !args.Contains("--verify-uninstall", StringComparer.Ordinal))
                System.Windows.MessageBox.Show("No se pudo abrir ConfigMiPC. Revisa %LOCALAPPDATA%\\ConfigMiPC\\startup-error.log.\n" + ex.Message, "ConfigMiPC");
            return 1;
        }
    }
    private static int Run(string[] args)
    {
        // Inno Setup checks the presence of this mutex; all app modes keep a handle.
        // The uninstall preflight is read-only and must work while the uninstaller is open.
        if (args.SequenceEqual(new[] { "--verify-uninstall" }))
            return VerifyUninstall();
        using var installationActivity = new Mutex(false, @"Local\ConfigMiPC.ApplicationRunning");
        if (Mutex.TryOpenExisting(@"Local\ConfigMiPC.Setup", out var setup))
        {
            setup.Dispose();
            System.Windows.MessageBox.Show("Cierra el instalador antes de abrir ConfigMiPC.", "ConfigMiPC");
            return 1;
        }
        if (args.Contains("--guardian", StringComparer.Ordinal))
        {
            if (!string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase))
                return 1;
            return RunGuardian();
        }
        return RunUi();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int VerifyUninstall()
    {
        try
        {
            return !Modules.GuardianStore.Settings().Enabled && Modules.GamingTuning.Pending() is null && Modules.PowerLimitReview.Pending() is null && Modules.OptimizationRuntime.Default.ActiveChanges().Length == 0 ? 0 : 1;
        }
        catch { return 1; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunUi()
    {
        var app = new App();
        return app.Run();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunGuardian()
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var context = new Forms.ApplicationContext();
        int exitCode = 0;
        bool stopping = false;
        using var host = new Modules.GuardianHost(code => { exitCode = code; stopping = true; context.ExitThread(); });
        // Establish a UI-thread synchronization context for async continuations without WPF.
        SynchronizationContext.SetSynchronizationContext(new Forms.WindowsFormsSynchronizationContext());
        host.Start();
        if (!stopping)
            Forms.Application.Run(context);
        return exitCode;
    }
}
