using System.Diagnostics;
using System.IO;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

// El controlador propio (src/Freno/freno.c). Se carga, cambia ese único interruptor y se quita: no queda nada funcionando.
internal sealed class OwnDriver : IBrakeWay
{
    private const string Service = "ConfigMiPCFreno", ServiceKey = @"SYSTEM\CurrentControlSet\Services\" + Service;
    private readonly DirectoryInfo folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "ConfigMiPC-" + Guid.NewGuid().ToString("N")));
    private bool released;
    public string Name => "el controlador propio";
    public bool Installed => false;
    public void Keep() => released = false;
    public string? Release(CancellationToken token)
    {
        var (code, before, after) = Load(false);
        if (code != 0)
            return Explain(code);
        if (before == 0)
            return "Ese freno no estaba puesto: la lentitud viene de otra cosa.";
        released = true;
        if (after == 0)
            return null;
        Restore();
        return "La laptop no deja cambiar ese interruptor.";
    }
    public void Restore()
    {
        if (!released)
            return;
        var (code, _, _) = Load(true);
        if (code != 0)
            throw new IOException(Explain(code));
        released = false;
    }
    internal static string Explain(int code) => code switch
    {
        577 or 1275 => "Windows no lo deja cargar: le falta la firma de Microsoft.",
        50 => "Solo sirve para procesadores Intel.",
        5 => "La laptop no deja cambiar ese interruptor.",
        _ => $"Windows no lo pudo cargar (código {code})."
    };
    private (int Code, int Before, int After) Load(bool on)
    {
        var file = Path.Combine(folder.FullName, "freno.sys");
        if (!File.Exists(file))
        {
            using var source = typeof(OwnDriver).Assembly.GetManifestResourceStream("ConfigMiPC.freno.sys") ?? throw new IOException("Falta el controlador en la app.");
            using var target = File.Create(file);
            source.CopyTo(target);
        }
        Sc("stop", Service);
        Sc("delete", Service);
        if (Sc("create", Service, "type=", "kernel", "start=", "demand", "binPath=", file) is not 0 and var create)
            return (create, 0, 0);
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(ServiceKey, true) ?? throw new IOException("Windows no registró el controlador.");
            key.SetValue("Poner", on ? 1 : 0, RegistryValueKind.DWord);
            var code = Sc("start", Service);
            return (code, key.GetValue("Antes") as int? ?? 0, key.GetValue("Despues") as int? ?? 1);
        }
        finally
        {
            Sc("stop", Service);
            Sc("delete", Service);
        }
    }
    private static int Sc(params string[] arguments) => Tool.Run(Path.Combine(Environment.SystemDirectory, "sc.exe"), 30, arguments);
    public void Dispose()
    {
        if (folder.Exists)
            folder.Delete(true);
    }
}
internal static class Tool
{
    internal static int Run(string file, int seconds, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Windows no inició la orden.");
        if (!process.WaitForExit(seconds * 1000))
        {
            process.Kill();
            throw new IOException("Windows tardó demasiado en responder.");
        }
        return process.ExitCode;
    }
}
