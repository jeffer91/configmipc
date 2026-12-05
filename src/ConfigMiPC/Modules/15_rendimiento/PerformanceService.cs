using System.Runtime.InteropServices;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class PerformanceService
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    private static (long Idle, long Total)? ReadTimes() => GetSystemTimes(out var i, out var k, out var u) ? (i, k + u) : null;
    internal static async Task<double?> Cpu(CancellationToken token, int delayMs = 1000)
    {
        var a = ReadTimes();
        await Task.Delay(delayMs, token);
        var b = ReadTimes();
        if (a is null || b is null)
            return null;
        var total = b.Value.Total - a.Value.Total;
        return total <= 0 ? null : Math.Clamp(100d * (1d - (b.Value.Idle - a.Value.Idle) / (double)total), 0, 100);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, ExtendedVirtual;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    internal static uint? MemoryLoad()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? status.Load : null;
    }
    internal static bool LowBattery()
    {
        var p = System.Windows.Forms.SystemInformation.PowerStatus;
        return p.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline && p.BatteryLifePercent >= 0 && p.BatteryLifePercent <= 0.20f;
    }
    internal static async Task<string> Snapshot(CancellationToken token)
    {
        var values = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            var cpu = await Cpu(token);
            if (cpu is not null)
                values.Add(cpu.Value);
        }
        var first = values.Count > 0 ? $"CPU global: promedio de {values.Count} muestras de 1 s: {values.Average():N1}%\n" + (values.Count == 3 && values.All(x => x >= 85) ? "Carga alta durante las tres muestras; revisar si persiste.\n" : "") : "CPU global: no disponible.\n";
        return first + await WindowsQuery.ReadPowerShell("""
function Section($name,[scriptblock]$query) {
  Write-Output ""; Write-Output "=== $name ==="
  try { $r=@(& $query); if($r.Count -eq 0){'No disponible'}else{$r | Format-Table -AutoSize | Out-String -Width 180} }
  catch { 'No disponible: '+$_.Exception.Message }
}
Section 'Memoria (MB)' {
  Get-CimInstance Win32_OperatingSystem | ForEach-Object {
    [pscustomobject]@{ TotalMB=[math]::Round($_.TotalVisibleMemorySize/1024); LibreMB=[math]::Round($_.FreePhysicalMemory/1024); UtilizadaPorcentaje=[math]::Round(100*(1-$_.FreePhysicalMemory/$_.TotalVisibleMemorySize),1) }
  }
}
Section 'Procesos con mayor memoria residente (MB)' {
  Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 12 ProcessName,Id,@{n='MB';e={[math]::Round($_.WorkingSet64/1MB)}}
}
Section 'Procesos CPU (contador instantáneo; puede superar 100 en varios núcleos)' {
  Get-CimInstance Win32_PerfFormattedData_PerfProc_Process | Where-Object {$_.Name -notin @('_Total','Idle')} | Sort-Object PercentProcessorTime -Descending | Select-Object -First 12 Name,IDProcess,PercentProcessorTime
}
Section 'Discos físicos (actividad y latencia si existe contador)' {
  Get-CimInstance Win32_PerfFormattedData_PerfDisk_PhysicalDisk | Select-Object Name,PercentDiskTime,CurrentDiskQueueLength,AvgDisksecPerTransfer,DiskBytesPersec
}
Section 'GPU (motores individuales, no sumar porcentajes)' {
  Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine | Sort-Object UtilizationPercentage -Descending | Select-Object -First 8 Name,UtilizationPercentage
}
Section 'Memoria GPU (bytes por adaptador)' {
  Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory | Select-Object Name,DedicatedUsage,SharedUsage
}
Section 'Zonas térmicas ACPI (no equivalen necesariamente a CPU o GPU)' {
  Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop | Where-Object {$_.CurrentTemperature -gt 0} | Select-Object InstanceName,@{n='Celsius';e={[math]::Round($_.CurrentTemperature/10.0-273.15,1)}}
}
Section 'Batería' { Get-CimInstance Win32_Battery | Select-Object Name,EstimatedChargeRemaining,BatteryStatus }
""", token);
    }
}
