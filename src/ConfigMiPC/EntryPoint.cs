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
            WriteErrorLog(ex);
            if (!args.Contains("--guardian", StringComparer.Ordinal) && !args.Contains("--verify-ui", StringComparer.Ordinal) && !args.Contains("--verify-uninstall", StringComparer.Ordinal))
                ShowStartupError("No se pudo abrir ConfigMiPC. Revisa %LOCALAPPDATA%\\ConfigMiPC\\startup-error.log.\n" + ex.Message);
            return 1;
        }
    }
    internal static void WriteErrorLog(Exception ex)
    {
        try
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "startup-error.log"), DateTimeOffset.Now.ToString("O") + Environment.NewLine + ex);
        }
        catch { }
    }
    private static int Run(string[] args)
    {
        // Inno Setup checks the presence of this mutex; all app modes keep a handle.
        // The uninstall preflight is read-only and must work while the uninstaller is open.
        if (args.SequenceEqual(new[] { "--verify-uninstall" }))
            return VerifyUninstall();
        // El instalador necesita que el vigilante se cierre. Queda anotado para volver a abrirlo solo.
        if (args.SequenceEqual(new[] { "--prepare-update" }))
            return PrepareUpdate();
        // Recién instalada: se espera a que el instalador termine de cerrarse.
        if (args.Contains("--after-install", StringComparer.Ordinal))
            for (int i = 0; i < 60 && Mutex.TryOpenExisting(@"Local\ConfigMiPC.Setup", out var closing); i++)
            {
                closing.Dispose();
                Thread.Sleep(500);
            }
        // Un momento con permiso de administrador, solo para quitar el freno del procesador.
        if (args is [Modules.BrakeWorker.Argument, var pipe, ..])
            return Modules.BrakeWorker.Work(pipe, args.ElementAtOrDefault(2));
        if (args.SequenceEqual(new[] { "--verify-freno" }))
            return VerifyBrakeFix();
        using var installationActivity = new Mutex(false, @"Local\ConfigMiPC.ApplicationRunning");
        if (Mutex.TryOpenExisting(@"Local\ConfigMiPC.Setup", out var setup))
        {
            setup.Dispose();
            ShowStartupError("Cierra el instalador antes de abrir ConfigMiPC.");
            return 1;
        }
        if (args.Contains("--guardian", StringComparer.Ordinal))
        {
            if (!string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase))
                return 1;
            return RunGuardian(args.Contains("--verify-guardian", StringComparer.Ordinal), args.Contains("--measure-guardian", StringComparer.Ordinal));
        }
        if (args.SequenceEqual(new[] { "--verify-care" }))
            return VerifyCare();
        return RunUi();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ShowStartupError(string text) => System.Windows.MessageBox.Show(text, "ConfigMiPC");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int VerifyUninstall()
    {
        try
        {
            return !Modules.GuardianStore.Settings().Enabled && Modules.GamingTuning.Pending() is null && !Modules.GameBoostRuntime.Default.Raised && Modules.PowerLimitReview.Pending() is null && Modules.OptimizationRuntime.Default.ActiveChanges().Length == 0 ? 0 : 1;
        }
        catch { return 1; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int PrepareUpdate()
    {
        if (Modules.GuardianStore.Settings().Enabled)
            Modules.GuardianStore.StopForUpdate();
        for (int i = 0; i < 90; i++)
        {
            if (!Modules.GuardianStore.RunningElsewhere())
                return 0;
            Thread.Sleep(1000);
        }
        return 1;
    }
    // Solo para la CI: activa el cuidado en segundo plano como el botón, comprueba que trabaja y lo desactiva.
    // 0 = correcto · 3 = tarea registrada, pero el entorno no la inició · 1 = fallo.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int VerifyCare()
    {
        var started = DateTimeOffset.Now;
        Modules.GuardianStore.Enable();
        bool registered = Modules.GuardianStore.HasStartup(), worked = false;
        while (!worked && DateTimeOffset.Now - started < TimeSpan.FromSeconds(100))
        {
            Thread.Sleep(1000);
            worked = Modules.GuardianStore.State().Heartbeat >= started;
        }
        Modules.GuardianStore.Disable();
        var closing = DateTimeOffset.Now;
        while (Modules.GuardianStore.RunningElsewhere() && DateTimeOffset.Now - closing < TimeSpan.FromSeconds(60))
            Thread.Sleep(1000);
        bool clean = !Modules.GuardianStore.HasStartup() && !Modules.GuardianStore.RunningElsewhere() && !Modules.GuardianStore.Settings().Enabled;
        return !registered || !clean ? 1 : worked ? 0 : 3;
    }
    // Solo para la CI: prueba real de las dos formas, con su permiso y su limpieza.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int VerifyBrakeFix()
    {
        var lines = new List<string>();
        var result = Modules.BrakeWorker.Ask(null, lines.Add, CancellationToken.None).GetAwaiter().GetResult();
        lines.AddRange(result!.Tries.Select(t => $"{t.Name}: {t.Why}"));
        lines.Add($"Elegida: {result.Chosen ?? "ninguna"} · antes {result.Before:N1} GHz · después {result.After:N1} GHz · {result.Warning}");
        System.IO.File.WriteAllLines(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "configmipc-freno.txt"), lines);
        return result.Tries.Length == 2 && result.Warning is null ? 0 : 1;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunUi()
    {
        var app = new App();
        return app.Run();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunGuardian(bool verify, bool measure)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var context = new Forms.ApplicationContext();
        if (verify && Modules.GuardianStore.Settings() is not { Enabled: true, Paused: true })
            return 1;
        int exitCode = 0;
        bool stopping = false;
        void Shutdown(int code)
        {
            exitCode = code;
            stopping = true;
            context.ExitThread();
        }
        // Only the lightweight WinForms message loop is used by Guardian.
        var synchronization = new Forms.WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(synchronization);
        using var engine = new Modules.GuardianEngine(Shutdown, new Modules.GuardianTray(), synchronization);
        using var verification = verify ? new Forms.Timer { Interval = 250 } : null;
        var started = DateTimeOffset.Now;
        engine.Start();
        if (verification is not null && !stopping)
        {
            verification.Tick += (_, _) =>
            {
                var state = Modules.GuardianStore.State();
                if (state.Heartbeat >= started && state.GuardianSamples > 0 && state.Status == "Pausado")
                    Shutdown(0);
                else if (DateTimeOffset.Now - started > TimeSpan.FromSeconds(45))
                    Shutdown(1);
            };
            verification.Start();
        }
        // Solo para la CI: tres minutos de trabajo real y su consumo medio de procesador, incluido el arranque.
        using var meter = measure ? new Forms.Timer { Interval = 180000 } : null;
        if (meter is not null && !stopping)
        {
            meter.Tick += (_, _) =>
            {
                using var self = System.Diagnostics.Process.GetCurrentProcess();
                var elapsed = DateTime.Now - self.StartTime;
                var cpu = 100 * self.TotalProcessorTime.TotalMilliseconds / (elapsed.TotalMilliseconds * Environment.ProcessorCount);
                System.IO.File.WriteAllText(System.IO.Path.Combine(ConfigMiPC.Core.LocalDatabase.DataFolder, "guardian-measure.txt"),
                    FormattableString.Invariant($"CPU media {cpu:N2} % · memoria {self.WorkingSet64 / 1048576} MB · {elapsed.TotalSeconds:N0} s · {Modules.GuardianStore.State().Status}"));
                Shutdown(cpu <= 1 ? 0 : 2);
            };
            meter.Start();
        }
        if (!stopping)
            Forms.Application.Run(context);
        if (verify && (exitCode != 0 || !stopping || Modules.GuardianStore.State().Heartbeat < started ||
            AppDomain.CurrentDomain.GetAssemblies().Any(a =>
                a.GetName().Name is "PresentationFramework" or "PresentationCore" or "WindowsBase")))
            return 1;
        return exitCode;
    }
}
