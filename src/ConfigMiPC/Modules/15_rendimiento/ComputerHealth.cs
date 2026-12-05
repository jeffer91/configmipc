using System.IO;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record HealthTile(string Name, string Value, string State, string Detail, double? Percent = null);
internal sealed record HealthSnapshot(DateTimeOffset Date, HealthTile[] Tiles, string[] CpuProcesses, string[] MemoryProcesses,
    string[] Findings, string[] Details, LimitSnapshot? Limits = null, MetricSeries[]? Series = null, string[]? IoProcesses = null);
internal static class ComputerHealth
{
    internal const string Normal = "Normal", Review = "Revisar", High = "Carga alta", Critical = "Alerta", Unknown = "Sin datos", Observed = "Uso observado";
    internal static HealthSnapshot? Last() => LocalDatabase.Default.Read<HealthSnapshot>("computer-health");
    internal static HealthTile LoadTile(string name, double? value, string detail)
    {
        if (value is not double p || !double.IsFinite(p) || p < 0 || p > 100)
            return new(name, "Sin medición", Unknown, detail);
        return new(name, $"{p:N1} %", p >= 85 ? High : p >= 70 ? Observed : Normal, detail, p);
    }
    internal static string SpaceState(long free, long total) => total <= 0 ? Unknown : SystemStorageReview.Level(free, total) switch
    {
        "CRÍTICO" => Critical,
        "ALERTA" => Critical,
        "PRECAUCIÓN" => Review,
        _ => Normal
    };
    internal static async Task<HealthSnapshot> Capture(CancellationToken token, IProgress<(int Done, int Total, string Stage)>? progress = null,
        int seconds = 3)
    {
        var tiles = new List<HealthTile>();
        var findings = new List<string>();
        var details = new List<string>();
        void Guard()
        {
            token.ThrowIfCancellationRequested();
            if (GamingSession.KnownGameOrRecordingRunning())
                throw new OperationCanceledException("Análisis aplazado por juego conocido u OBS.");
        }
        void Stage(int n, string name)
        {
            Guard();
            progress?.Report((n, 6, name));
        }
        seconds = Math.Clamp(seconds, 3, 120);
        Stage(0, $"CPU, RAM y discos · {seconds} muestras");
        var sampleProgress = new DirectProgress<int>(n => { Guard(); progress?.Report((0, 6, $"Muestreo {n}/{seconds} s · CPU, RAM, discos y frecuencia")); });
        var perf = await PerformanceReview.Capture(token, seconds, sampleProgress);
        tiles.Add(LoadTile("Procesador", perf.Cpu, "Promedio de " + seconds + " muestras de 1 segundo. " + Safe(NativeHardware.Cpu)));
        tiles.Add(LoadTile("Memoria RAM", perf.Memory, "Promedio de " + seconds + " muestras. " + Safe(NativeHardware.Memory)));
        foreach (var drive in new[] { "C:", "D:" })
        {
            var s = perf.Series?.FirstOrDefault(x => x.Name == drive);
            if (s is null)
                continue;
            var lat = perf.Series?.FirstOrDefault(x => x.Name == drive + " latency")?.Average;
            var rate = perf.Series?.FirstOrDefault(x => x.Name == drive + " bytes")?.Average;
            var tile = LoadTile("Actividad " + drive, s.Values.All(v => v.HasValue) ? s.Average : null,
                $"Pico: {s.Peak?.ToString("N1") ?? "sin datos"} % · " +
                $"latencia media: {lat?.ToString("N1") ?? "sin datos"} ms · " +
                $"transferencia media: {(rate / 1048576d)?.ToString("N2") ?? "sin datos"} MB/s.");
            if (s.Values.Length >= 30 && s.Values.TakeLast(30).All(v => v >= 85) && lat >= 20)
                tile = tile with
                {
                    State = Review
                };
            tiles.Add(tile);
        }
        var freq = perf.Series?.FirstOrDefault(x => x.Name == "CPU MHz");
        var effective = perf.Series?.FirstOrDefault(x => x.Name == "CPU performance");
        tiles.Add(new("Frecuencia CPU", freq?.Average is double cpuMhz ? $"{cpuMhz:N0} MHz" : "No disponible", Unknown,
            $"Pico de frecuencia reportada: {freq?.Peak?.ToString("N0") ?? "sin datos"} MHz. " +
            $"Rendimiento relativo máximo: {effective?.Peak?.ToString("N1") ?? "sin datos"} %. " +
            "No prueba límites térmicos o eléctricos."));
        findings.AddRange(perf.Findings);
        Stage(1, "Capacidad, hardware y alimentación");
        var volumes = VolumeService.Read();
        foreach (var v in volumes.Take(8))
        {
            tiles.Add(new("Espacio " + v.Root, $"{v.FreeGB:N1} GB libres", SpaceState(v.FreeBytes, v.TotalBytes),
                $"{v.UsedPercent:N1}% ocupado de {v.TotalGB:N1} GB; {v.Format}", v.UsedPercent));
        }
        if (volumes.Count == 0)
            tiles.Add(new("Almacenamiento", "No disponible", Unknown, "No se pudieron enumerar unidades fijas."));
        details.Add(Safe(NativeHardware.Computer));
        details.Add(Safe(NativeHardware.Windows));
        details.Add(Safe(NativeHardware.Graphics));
        var battery = Safe(NativeHardware.Battery);
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        var connected = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
        var known = power.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Unknown;
        tiles.Add(new("Alimentación", connected ? "Conectado" : PerformanceService.LowBattery() ? "Batería baja" : known ? "En batería" : "No disponible",
            PerformanceService.LowBattery() ? Review : known ? Normal : Unknown, battery));
        Stage(2, "GPU, salud de discos y sensores");
        // Providers have independent result flags; an empty or failed query never becomes healthy.
        var providers = await ReadProviders(token);
        Guard();
        var gpu = providers.FirstOrDefault(x => x.Name == "gpu");
        var gpuMax = gpu is { Ok: true, Rows.Length: > 0 } ? gpu.Rows.Select(x => Number(x, "Usage")).Where(x => x.HasValue).Max() : null;
        Guard();
        var nvidia = await NvidiaReading(token);
        Guard();
        if (nvidia.Length > 0)
        {
            foreach (var n in nvidia)
            {
                tiles.Add(LoadTile(n.Name, n.Usage, "Uso informado por NVIDIA, instantánea. " +
(n.Clock is double mhz ? $"Frecuencia actual: {mhz:N0} MHz." : "Frecuencia no disponible.") +
                    (n.MemoryUsed is double used ? $" · VRAM {used:N0}/{n.MemoryTotal:N0} MiB." : "")));
                tiles.Add(new("Temperatura · " + n.Name, n.Temp is double temp ? $"{temp:N0} °C" : "No disponible", Unknown,
                    "Lectura del controlador; sin umbral específico del modelo no se certifica temperatura segura."));
            }
        }
        if (gpuMax.HasValue || nvidia.Length == 0)
            tiles.Add(LoadTile("GPU · motor más activo", gpuMax, "Instantánea del motor más ocupado, no uso total de GPU. " +
                (gpuMax.HasValue ? "" : ProviderReason(gpu) + " ") + Safe(NativeHardware.Graphics)));
        else
            details.Add("Contadores generales GPU: " + ProviderReason(gpu));
        var physical = providers.FirstOrDefault(x => x.Name == "disks");
        if (physical is { Ok: true, Rows.Length: > 0 })
        {
            foreach (var row in physical.Rows.Take(8))
            {
                var health = Str(row, "Health");
                var operational = Str(row, "Operational");
                var state = health.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase) ? Critical : health.Equals("Warning",
                    StringComparison.OrdinalIgnoreCase) ? Review :
                    health.Equals("Healthy", StringComparison.OrdinalIgnoreCase) && operational.Equals("OK",
                        StringComparison.OrdinalIgnoreCase) ? Normal : Unknown;
                var label = Str(row, "Name");
                tiles.Add(new("Salud física · " + label, health, state, "Estado comunicado por Windows: " + operational +
                    ". No sustituye pruebas SMART completas."));
            }
        }
        else
            tiles.Add(new("Salud física de discos", "No disponible", Unknown, "Windows no devolvió un estado verificable. " + ProviderReason(physical)));
        var reliability = providers.FirstOrDefault(x => x.Name == "reliability");
        if (reliability is { Ok: true })
            foreach (var row in reliability.Rows)
            {
                var read = Number(row, "ReadErrors");
                var write = Number(row, "WriteErrors");
                var wear = Number(row, "Wear");
                var temp = Number(row, "Temperature");
                var hours = Number(row, "Hours");
                bool reliabilityKnown = read.HasValue || write.HasValue || wear.HasValue || temp.HasValue || hours.HasValue;
                tiles.Add(new("Fiabilidad · " + Str(row, "Name"),
reliabilityKnown ? (wear.HasValue ? $"Desgaste {wear:N0}%" : "Lectura parcial") : "No disponible", read > 0 || write > 0 ? Review : Unknown,
                    $"Errores no corregidos de lectura/escritura: {read?.ToString("N0") ?? "—"}/{write?.ToString("N0") ?? "—"} · " +
                    $"temperatura {temp?.ToString("N0") ?? "—"} °C · horas {hours?.ToString("N0") ?? "—"}. " +
                    "Datos del controlador, no SMART completo. " +
                    (reliabilityKnown ? "" : Str(row, "Error"))));
            }
        var gpuMemory = providers.FirstOrDefault(x => x.Name == "gpuMemory");
        if (gpuMemory is { Ok: true })
            foreach (var row in gpuMemory.Rows)
                details.Add(
                    $"GPU (identificador Windows) {Str(row, "Name")} · " +
                    $"memoria dedicada {(Number(row, "DedicatedUsage") / 1048576d)?.ToString("N0") ?? "—"} MB · " +
                    $"compartida {(Number(row, "SharedUsage") / 1048576d)?.ToString("N0") ?? "—"} MB.");
        var thermal = providers.FirstOrDefault(x => x.Name == "thermal");
        if (thermal is { Ok: true, Rows.Length: > 0 })
        {
            var values = thermal.Rows.Select(x => Number(x, "Celsius")).Where(x => x.HasValue && x.Value >= -20 && x.Value <= 150).Select(x =>
                x!.Value).ToArray();
            tiles.Add(values.Length == 0 ? new("Temperaturas", "No disponible", Unknown,
"Sensores sin lectura válida.") : new("Temperaturas ACPI", $"{values.Max():N1} °C", Unknown,
                "Zona ACPI más caliente, no necesariamente CPU/GPU. Sin límite térmico específico del fabricante."));
            foreach (var row in thermal.Rows.Take(8))
                details.Add("Zona térmica: " + Str(row, "Name") + " · " + Str(row, "Celsius") + " °C");
        }
        else
            tiles.Add(new("Temperaturas", "No disponible", Unknown, "No se infiere temperatura de CPU/GPU a partir de ACPI. " + ProviderReason(thermal)));
        Stage(3, "Dispositivos y eventos recientes de Windows");
        var devices = providers.FirstOrDefault(x => x.Name == "devices");
        var deviceCount = CountRows(devices);
        tiles.Add(new("Dispositivos", deviceCount is int dc ? $"{dc} problemas registrados" : "No disponible",
            deviceCount is null ? Unknown : deviceCount > 0 ? Review : Normal, "Códigos de problema de dispositivos presentes. " + ProviderReason(devices)));
        if (devices is { Ok: true })
            foreach (var row in devices.Rows.Take(12))
                details.Add("Dispositivo: " + Str(row, "Name") + " · código " + Str(row, "Code"));
        var events = providers.FirstOrDefault(x => x.Name == "events");
        var eventCount = CountRows(events);
        tiles.Add(new("Eventos del sistema", eventCount is int ec ? (ec >= 50 ? "50+" : ec.ToString()) + " eventos" : "No disponible",
eventCount is null ? Unknown : eventCount > 0 ? Review : Normal, "Errores de hardware/almacenamiento (7 días; máximo 50). " +
            ProviderReason(events)));
        if (events is { Ok: true })
            foreach (var row in events.Rows.Take(20))
                details.Add("Evento: " + Str(row, "Date") + " · " + Str(row, "Provider") + " · ID " + Str(row, "Id"));
        foreach (var t in tiles.Where(t => t.State is Critical or Review or High))
            findings.Add(t.Name + ": " + t.Value + " · " + t.State + ". " + t.Detail);
        foreach (var p in providers.Where(x => !x.Ok))
            details.Add(p.Name + ": " + ProviderReason(p));
        Stage(4, "Comprobando restricciones de configuración");
        var limits = await HardwareLimits.Capture(token, physical);
        Stage(5, "Guardando resultado local");
        var result = new HealthSnapshot(DateTimeOffset.Now, tiles.ToArray(), perf.CpuProcesses ?? [], perf.Processes,
            findings.Distinct().ToArray(), details.ToArray(), limits, perf.Series, perf.IoProcesses);
        LocalDatabase.Default.Write("computer-health", result);
        progress?.Report((6, 6, "Análisis general completado"));
        return result;
    }
    private sealed class DirectProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
    private static string Safe(Func<string> read)
    {
        try
        {
            return read();
        }
        catch { return "No disponible"; }
    }
    private static string ProviderReason(DiagnosticProvider? p) =>
        p is { Ok: true } ? p.Rows.Length == 0 ? "Consulta completada sin filas." : "Consulta completada." : p?.Error ?? "Proveedor sin respuesta.";
    private static int? CountRows(DiagnosticProvider? p) => p is { Ok: true } ? p.Rows.Length : null;
    private static string Str(JsonElement x, string key) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty(key, out var v) &&
        v.ValueKind != JsonValueKind.Null ? v.ToString() : "No disponible";
    private static double? Number(JsonElement x, string key) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty(key, out var v) &&
        v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;
    internal sealed record NvidiaSample(string Name, double? Usage, double? Temp, double? Clock, double? MemoryUsed, double? MemoryTotal);
    internal static async Task<NvidiaSample[]> NvidiaReading(CancellationToken token)
    {
        // Use only fixed driver installation paths, never search arbitrary PATH.
        var exe = new[] { Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI",
            "nvidia-smi.exe") }.FirstOrDefault(File.Exists);
        if (exe is null)
            return [];
        try
        {
            var raw = await WindowsQuery.Run(exe, ["--query-gpu=name,utilization.gpu,temperature.gpu,clocks.current.graphics,memory.used,memory.total",
                "--format=csv,noheader,nounits"], token, 7);
            double? ParseValue(string s) => double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= 0 ? v : null;
            return raw.Split('\n').Select(x => x.Split(',')).Where(a => a.Length == 6 && a[0].Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                .Take(8).Select(a => new NvidiaSample(a[0].Trim(), ParseValue(a[1]), ParseValue(a[2]), ParseValue(a[3]), ParseValue(a[4]),
                    ParseValue(a[5]))).ToArray();
        }
        catch (OperationCanceledException) { throw; }
        catch { return []; }
    }
    private static async Task<DiagnosticProvider[]> ReadProviders(CancellationToken token)
    {
        // Start independent groups together so slow providers do not add their timeouts.
        var basic = DiagnosticProviders.Batch(["devices", "events"], """
Check 'devices' {
    Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' -OperationTimeoutSec 5 |
        Where-Object {$_.Present -ne $false} |
        Select-Object -First 100 @{n='Name';e={$_.Name}},
            @{n='Code';e={$_.ConfigManagerErrorCode}}
}
Check 'events' {
 $filter=@{LogName='System';StartTime=(Get-Date).AddDays(-7);Level=1,2;ProviderName=@('disk','Ntfs','Microsoft-Windows-Ntfs',
     'Microsoft-Windows-WHEA-Logger','stornvme','storahci','Microsoft-Windows-StorPort')}
 try { Get-WinEvent -FilterHashtable $filter -MaxEvents 50 -ErrorAction Stop | Select-Object @{n='Date';e={$_.TimeCreated.ToString('s')}},
     @{n='Provider';e={$_.ProviderName}},Id }
 catch { if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw} }
}
""", token, 12);
        var physical = DiagnosticProviders.Batch(["disks"], """
Check 'disks' {
    Get-CimInstance -Namespace root/Microsoft/Windows/Storage -ClassName MSFT_PhysicalDisk -OperationTimeoutSec 6 |
        Select-Object -First 8 @{n='Name';e={$_.FriendlyName}},
            FriendlyName,
            @{n='BusType';e={switch([int]$_.BusType){7{'USB'} 11{'SATA'} 17{'NVMe'} 8{'RAID'} 10{'SAS'} default{[string]$_.BusType}}}},
            @{n='Health';e={switch($_.HealthStatus){0{'Healthy'} 1{'Warning'} 2{'Unhealthy'} default{'Unknown'}}}},
            @{n='Operational';e={if(@($_.OperationalStatus).Count -eq 1 -and $_.OperationalStatus[0] -eq 2){'OK'}else{($_.OperationalStatus -join ', ')}}}
}
""", token, 12);
        var graphics = DiagnosticProviders.Batch(["gpu", "gpuMemory", "thermal"], """
Check 'gpu' {
    Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -OperationTimeoutSec 5 |
        Sort-Object UtilizationPercentage -Descending |
        Select-Object -First 40 Name,
            @{n='Usage';e={[double]$_.UtilizationPercentage}}
}
Check 'gpuMemory' { Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory -OperationTimeoutSec 4 | Select-Object -First 8 Name,
    DedicatedUsage,SharedUsage }
Check 'thermal' {
    Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -OperationTimeoutSec 5 |
        Where-Object {$_.CurrentTemperature -gt 0} |
        Select-Object -First 8 @{n='Name';e={$_.InstanceName}},
            @{n='Celsius';e={[math]::Round($_.CurrentTemperature/10.0-273.15,1)}}
}
""", token, 12);
        var smart = DiagnosticProviders.Batch(["reliability"], """
Check 'reliability' {
 Get-PhysicalDisk -ErrorAction Stop | Select-Object -First 8 | ForEach-Object {
  $d=$_; try { $r=$d | Get-StorageReliabilityCounter -ErrorAction Stop; [pscustomobject]@{Name=$d.FriendlyName;Temperature=$r.Temperature;
Wear=$r.Wear;ReadErrors=$r.ReadErrorsUncorrected;WriteErrors=$r.WriteErrorsUncorrected;
      Hours=$r.PowerOnHours} } catch { [pscustomobject]@{Name=$d.FriendlyName;Error=$_.Exception.Message} }
 }
}
""", token, 12);
        var groups = await Task.WhenAll(basic, physical, graphics, smart);
        return groups.SelectMany(group => group).ToArray();
    }
}
