using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

// Archivo de hibernación. Solo se cambia con la orden oficial de Windows, que también lo vuelve a crear.
internal static class Hibernation
{
    internal const long Minimum = 2L * 1073741824;
    private const string RemovedKey = "hibernation-removed";
    // Quitada desde esta app: se ofrece volver a activarla.
    internal static bool Removed => LocalDatabase.Default.Read<bool>(RemovedKey);
    internal static long Bytes()
    {
        var root = new DirectoryInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        // El archivo está en uso y oculto: se lee su tamaño desde la carpeta, sin abrirlo.
        return root.EnumerateFiles("hiberfil.sys", new EnumerationOptions { AttributesToSkip = 0 }).FirstOrDefault()?.Length ?? 0;
    }
    internal static bool Enabled()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
        return (key?.GetValue("HibernateEnabled") ?? key?.GetValue("HibernateEnabledDefault")) is int value ? value != 0 : Bytes() > 0;
    }
    internal static void Set(bool on)
    {
        if (!on || !Enabled())
            Elevated.Run("powercfg.exe", "/hibernate", on ? "on" : "off");
        var clock = Stopwatch.StartNew();
        while (on ? !Enabled() : Enabled() || Bytes() > 0)
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(10))
                throw new IOException("Windows no confirmó el cambio de la hibernación.");
            Thread.Sleep(300);
        }
        LocalDatabase.Default.Write(RemovedKey, !on);
        LocalHistory.Add("Hibernación", "Windows", on ? "Activada de nuevo" : "Quitada con tu permiso");
    }
}
