using System.ComponentModel;
using System.Diagnostics;
using System.IO;
namespace ConfigMiPC.Modules;

// Una sola orden de Windows con permiso de administrador. Windows muestra su propia pregunta; la app sigue sin privilegios.
internal static class Elevated
{
    internal static void Run(string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("Windows no inició la orden.");
            if (!process.WaitForExit(60000))
                throw new IOException("Windows tardó demasiado en responder.");
            if (process.ExitCode != 0)
                throw new IOException($"Windows no aceptó el cambio (código {process.ExitCode}).");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new IOException("No diste el permiso de administrador."); }
    }
}
