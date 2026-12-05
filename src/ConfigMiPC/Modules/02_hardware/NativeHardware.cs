using System.Runtime.InteropServices;
using System.Text;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal static class NativeHardware
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus memory);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort groupNumber);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice display, uint flags);
    private static string Value(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key?.GetValue(name)?.ToString()?.Trim() is { Length: > 0 } value ? value : "No disponible";
    }
    private static string GB(ulong n) => $"{n / 1073741824d:N2} GB";
    internal static string Cpu()
    {
        const string cpu = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
        var threads = GetActiveProcessorCount(0xffff);
        return $"Modelo: {Value(cpu, "ProcessorNameString")}\nProcesadores lógicos activos: {(threads == 0 ? "No disponible" : threads.ToString())}\nArquitectura: {RuntimeInformation.OSArchitecture}";
    }
    internal static string Computer()
    {
        const string bios = @"HARDWARE\DESCRIPTION\System\BIOS";
        return $"Fabricante: {Value(bios, "SystemManufacturer")}\nModelo: {Value(bios, "SystemProductName")}\nBIOS: {Value(bios, "BIOSVersion")}";
    }
    internal static uint ActiveLogicalProcessors() => GetActiveProcessorCount(0xffff);
    internal static ulong? UsableMemoryKiB()
    {
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref m) && m.TotalPhys > 0 ? m.TotalPhys / 1024 : null;
    }
    internal static ulong? InstalledMemoryKiB() => GetPhysicallyInstalledSystemMemory(out var kb) && kb > 0 ? kb : null;
    internal static string Memory()
    {
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        var installed = GetPhysicallyInstalledSystemMemory(out var kb) ? $"{kb / 1048576d:N2} GB" : "No disponible";
        return GlobalMemoryStatusEx(ref m) ? $"RAM instalada: {installed}\nRAM física utilizable: {GB(m.TotalPhys)}\nRAM disponible: {GB(m.AvailPhys)}\nUso: {m.Load}%" : $"RAM instalada: {installed}\nRAM utilizable: No disponible";
    }
    internal static string Graphics()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (uint i = 0; i < 64; i++)
        {
            var d = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(null, i, ref d, 0))
                break;
            if ((d.StateFlags & 8) == 0 && !string.IsNullOrWhiteSpace(d.DeviceString))
                result.Add(d.DeviceString);
        }
        return (result.Count == 0 ? "No disponible" : string.Join("\n", result)) + "\nAdaptadores enumerados por Windows; una GPU no enumerada no se considera ausente.";
    }
    internal static string Volumes()
    {
        var volumes = VolumeService.Read();
        return volumes.Count == 0 ? "No disponible" : string.Join("\n", volumes.Select(v => $"{v.Root} {v.Label} · {v.Format} · {v.FreeGB:N2} GB libres / {v.TotalGB:N2} GB" + (v.IsSystem ? " · Windows" : "")));
    }
    internal static string Windows()
    {
        const string os = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        return $"Windows · compilación {Environment.OSVersion.Version.Build}\nEdición: {Value(os, "EditionID")}\nVersión: {Value(os, "DisplayVersion")}\nRevisión UBR: {Value(os, "UBR")}\nActivación: consultar diagnóstico detallado o Configuración de Windows.";
    }
    internal static string Battery()
    {
        if (!GetSystemPowerStatus(out var s))
            return "No disponible";
        var ac = s.ACLineStatus switch
        {
            0 => "Batería",
            1 => "Conectado al cargador",
            _ => "No disponible"
        };
        var battery = s.BatteryFlag == 255 ? "No disponible" : (s.BatteryFlag & 128) != 0 ? "Sin batería" : s.BatteryLifePercent <= 100 ? s.BatteryLifePercent + "%" : "No disponible";
        return $"Alimentación: {ac}\nBatería: {battery}";
    }
    internal static readonly (string Name, Func<string> Read)[] Sections = [
        ("Procesador",Cpu),("Equipo",Computer),("Memoria",Memory),("Gráficos",Graphics),("Unidades",Volumes),("Windows",Windows),("Batería",Battery)
    ];
    internal static string Read(CancellationToken token, IProgress<HardwareService.ProgressInfo>? progress = null)
    {
        var output = new StringBuilder();
        for (int i = 0; i < Sections.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var section = Sections[i];
            progress?.Report(new(i, Sections.Length, section.Name, output.ToString()));
            output.AppendLine(section.Name.ToUpperInvariant());
            try
            {
                output.AppendLine(section.Read());
            }
            catch (Exception ex) { output.AppendLine("No disponible: " + ex.Message); }
            output.AppendLine();
            progress?.Report(new(i + 1, Sections.Length, section.Name, output.ToString()));
        }
        output.AppendLine("Diagnóstico rápido de solo lectura, sin PowerShell ni WMI. Los datos ausentes no indican un fallo físico.");
        return output.ToString();
    }
}
