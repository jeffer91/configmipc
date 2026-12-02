using System.Runtime.CompilerServices;
using Forms=System.Windows.Forms;
namespace ConfigMiPC;
internal static class EntryPoint
{
    [STAThread]
    internal static int Main(string[] args)
    {
        if(args.Contains("--guardian",StringComparer.Ordinal))
        {
            if(!string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath),"ConfigMiPC.exe",StringComparison.OrdinalIgnoreCase))return 1;
            return RunGuardian();
        }
        return RunUi();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunUi(){var app=new App();app.InitializeComponent();return app.Run();}
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunGuardian()
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var context=new Forms.ApplicationContext();
        int exitCode=0;bool stopping=false;
        using var host=new Modules.GuardianHost(code=>{exitCode=code;stopping=true;context.ExitThread();});
        // Establish a UI-thread synchronization context for async continuations without WPF.
        SynchronizationContext.SetSynchronizationContext(new Forms.WindowsFormsSynchronizationContext());
        host.Start();
        if(!stopping)Forms.Application.Run(context);
        return exitCode;
    }
}
