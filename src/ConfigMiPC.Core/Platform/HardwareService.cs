using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
namespace ConfigMiPC.Modules;

internal static class HardwareService
{
    // Fixed read-only commands. No user strings enter the command.
    private const string Script = """
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$result = [ordered]@{}
function Collect($name, [scriptblock]$query) {
    try { $result[$name] = @(& $query) }
    catch { $result[$name] = @([pscustomobject]@{ Estado = 'No disponible'; Detalle = $_.Exception.Message }) }
}
Collect 'Procesador' { Get-CimInstance Win32_Processor | Select-Object Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed }
Collect 'Equipo' { Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer, Model, TotalPhysicalMemory }
Collect 'Memoria' { Get-CimInstance Win32_PhysicalMemory | Select-Object Capacity, Speed, ConfiguredClockSpeed, DeviceLocator }
Collect 'Ranuras de memoria' { Get-CimInstance Win32_PhysicalMemoryArray | Select-Object MemoryDevices, MaxCapacity }
Collect 'Gráficos' { Get-CimInstance Win32_VideoController | Select-Object Name, AdapterRAM, DriverVersion }
Collect 'Discos físicos' { Get-PhysicalDisk | Select-Object FriendlyName, MediaType, BusType, Size, HealthStatus, OperationalStatus }
Collect 'Temperaturas de almacenamiento' { Get-PhysicalDisk | ForEach-Object { $d = $_; try { $c = $d | Get-StorageReliabilityCounter -ErrorAction Stop; [pscustomobject]@{ Disco=$d.FriendlyName; Temperatura=$c.Temperature; Desgaste=$c.Wear } } catch { [pscustomobject]@{ Disco=$d.FriendlyName; Estado='Sensor no disponible' } } } }
Collect 'Windows' { Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, BuildNumber, OSArchitecture }
Collect 'Activación' { Get-CimInstance SoftwareLicensingProduct -Filter "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL" | Select-Object Name, LicenseStatus }
Collect 'Batería' { Get-CimInstance Win32_Battery | Select-Object Name, EstimatedChargeRemaining, BatteryStatus }
Collect 'Red activa' { Get-CimInstance Win32_NetworkAdapter -Filter 'NetEnabled=True' | Select-Object Name, Speed, AdapterType }
$result | ConvertTo-Json -Depth 6 -Compress
""";
    internal sealed record ProgressInfo(int Completed, int Total, string Stage, string Output);
    internal static async Task<string> ReadAsync(CancellationToken token, IProgress<ProgressInfo>? progress = null)
    {
        var lines = Script.Split('\n').Select(x => x.TrimEnd('\r')).ToArray();
        var first = Array.FindIndex(lines, x => x.StartsWith("Collect '", StringComparison.Ordinal));
        var prefix = string.Join("\n", lines.Take(first));
        var names = new[] { "Memoria", "Ranuras de memoria", "Gráficos", "Discos físicos", "Temperaturas de almacenamiento", "Activación" };
        var groups = lines.Where(x => x.StartsWith("Collect '", StringComparison.Ordinal) && names.Contains(x.Split('\'')[1])).ToArray();
        var result = new StringBuilder();
        var failures = 0;
        var consecutiveTimeouts = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var name = groups[i].Split('\'')[1];
            progress?.Report(new(i, groups.Length, name, result.ToString()));
            try
            {
                result.Append(await ReadGroup(prefix + "\n" + groups[i] + "\n$result | ConvertTo-Json -Depth 6 -Compress", token));
                consecutiveTimeouts = 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex) { failures++; consecutiveTimeouts = ex is TimeoutException ? consecutiveTimeouts + 1 : 0; result.AppendLine(name.ToUpperInvariant()); result.AppendLine("  Consulta no disponible: " + ex.Message); result.AppendLine(); }
            progress?.Report(new(i + 1, groups.Length, name, result.ToString()));
            if (consecutiveTimeouts >= 2)
            {
                result.AppendLine($"Se omitieron {groups.Length - i - 1} consultas adicionales: proveedor de Windows no responde. Revisa Windows Update y diagnóstico nativo.");
                failures += groups.Length - i - 1;
                break;
            }
        }
        result.AppendLine(failures == 0 ? "Consultas terminadas; los proveedores pueden reportar datos no disponibles." : $"Resultado parcial: {failures} de {groups.Length} consultas no completadas.");
        result.AppendLine("Temperaturas CPU/GPU y memoria gráfica exacta no verificadas. LicenseStatus 1 indica entrada con licencia.");
        return result.ToString();
    }
    private static async Task<string> ReadGroup(string script, CancellationToken token)
    {
        var exe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            psi.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar el diagnóstico.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            var json = await output.WaitAsync(timeout.Token);
            var stderr = await error.WaitAsync(timeout.Token);
            if (process.ExitCode != 0)
                throw new InvalidOperationException("Consulta de Windows fallida: " + stderr);
            using var doc = JsonDocument.Parse(json);
            var sb = new StringBuilder();
            foreach (var group in doc.RootElement.EnumerateObject())
            {
                sb.AppendLine(group.Name.ToUpperInvariant());
                if (group.Value.ValueKind != JsonValueKind.Array || group.Value.GetArrayLength() == 0)
                    sb.AppendLine("  No detectado o no disponible");
                else
                    foreach (var item in group.Value.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object)
                        {
                            sb.AppendLine("  " + item);
                            continue;
                        }
                        foreach (var field in item.EnumerateObject())
                            sb.AppendLine("  " + field.Name + ": " + Format(field.Name, field.Value));
                        sb.AppendLine();
                    }
                sb.AppendLine();
            }

            return sb.ToString();
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            if (!token.IsCancellationRequested)
                throw new TimeoutException("Esta sección superó 10 segundos.");
            throw;
        }
    }
    private static string Format(string key, JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Null)
            return "No disponible";
        if ((key is "Size" or "Capacity" or "TotalPhysicalMemory" or "AdapterRAM") && v.TryGetInt64(out var bytes))
            return $"{bytes / 1073741824d:N2} GB";
        if ((key is "Speed" or "ConfiguredClockSpeed" or "MaxClockSpeed") && v.ValueKind == JsonValueKind.Number)
            return v.ToString() + " (unidad según proveedor)";
        return v.ToString();
    }
}
