using System.Diagnostics;
using System.Runtime.InteropServices;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record PerformanceReading(DateTimeOffset Date, double? Cpu, double? Memory, double? Disk, string[] Findings, string[] Processes,
    string[]? CpuProcesses = null, MetricSeries[]? Series = null, string[]? IoProcesses = null);
internal sealed record MetricSeries(string Name, double?[] Values)
{
    internal double? Average => Values.Any(x => x.HasValue) ? Values.Where(x => x.HasValue).Average() : null;
    internal double? Peak => Values.Any(x => x.HasValue) ? Values.Where(x => x.HasValue).Max() : null;
}
internal static class PerformanceReview
{
    internal static PerformanceReading[] History() => LocalDatabase.Default.Read<PerformanceReading[]>("performance-review") ?? [];
    internal static async Task<PerformanceReading> Capture(CancellationToken token, int seconds = 3, IProgress<int>? progress = null,
        IProgress<MetricSeries[]>? live = null)
    {
        using var disk = new DiskActivityProbe();
        var start = ProcessTimes();
        var ioStart = IoTimes();
        seconds = Math.Clamp(seconds, 3, 120);
        var series = new[] { "CPU", "RAM", "C:", "D:", "C: latency", "D: latency", "C: bytes", "D: bytes", "CPU MHz",
            "CPU performance" }.ToDictionary(k => k, k => new List<double?>());
        var clock = Stopwatch.StartNew();
        var cpus = new List<double>();
        var memories = new List<double>();
        var disks = new List<double>();
        for (int i = 0; i < seconds; i++)
        {
            var cpu = await PerformanceService.Cpu(token, 1000);
            if (cpu is double c)
                cpus.Add(c);
            var mem = PerformanceService.MemoryLoad();
            if (mem is uint m)
                memories.Add(m);
            var sample = disk.Read();
            var drives = sample.Where(x => x.Key is "C:" or "D:").Select(x => x.Value).ToArray();
            if (drives.Length > 0)
                disks.Add(drives.Max());
            foreach (var key in series.Keys)
                series[key].Add(key == "CPU" ? cpu : key == "RAM" ? mem is uint mm ? (double?)mm : null : sample.TryGetValue(key,
                    out var value) ? value : null);
            progress?.Report(i + 1);
            if (live is not null)
                live.Report(series.Where(x => x.Key is "CPU" or "RAM" or "C:" or "D:").Select(x => new MetricSeries(x.Key, x.Value.ToArray())).ToArray());
        }
        var elapsed = clock.Elapsed.TotalSeconds;
        var end = ProcessTimes();
        var io = IoTimes().Where(x => ioStart.TryGetValue(x.Key, out var before) && x.Value.Bytes >= before.Bytes).Select(x => (x.Value.Name,
Rate: (x.Value.Bytes - ioStart[x.Key].Bytes) / Math.Max(0.001, elapsed) / 1048576d)).GroupBy(x => x.Name,
StringComparer.OrdinalIgnoreCase).Select(g => (Name: g.Key, Rate: g.Sum(x => x.Rate))).Where(x => x.Rate > 0).OrderByDescending(x =>
            x.Rate).Take(10).Select(x => $"{x.Name}: {x.Rate:N2} MB/s E/S total").ToArray();
        var cpuProcesses = end.Where(x => start.TryGetValue(x.Key, out var old) && x.Value.Seconds >= old.Seconds)
            .Select(x => (x.Value.Name, Percent: 100 * (x.Value.Seconds - start[x.Key].Seconds) / Math.Max(0.001, elapsed) / Environment.ProcessorCount))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(g => (Name: g.Key, Percent: g.Sum(x => x.Percent), Count: g.Count()))
            .OrderByDescending(x => x.Percent).Take(8).Select(x =>
                $"{x.Name} ({x.Count}): {Math.Clamp(x.Percent, 0, 100):N1}% CPU global aproximada").ToArray();
        var findings = new List<string>();
        void Evaluate(List<double> values, double threshold, string label, string advice)
        {
            if (values.Count != seconds)
                findings.Add(label + ": medición incompleta.");
            else if (values.All(v => v >= threshold))
                findings.Add(label + ": carga alta durante toda la captura. " + advice);
            else if (values.Average() >= threshold)
                findings.Add(label + ": promedio alto, pero no en todas las muestras. Repite en reposo. " + advice);
            else if (values.Max() >= threshold)
                findings.Add(label + $": pico de {values.Max():N1}% aunque el promedio es {values.Average():N1}%. " + advice);
            else
                findings.Add(label + ": sin picos altos observados en esta captura.");
        }
        Evaluate(cpus, 85, "CPU", "Revisa procesos activos en el Administrador de tareas.");
        Evaluate(memories, 85, "RAM", "Revisa aplicaciones con mayor memoria y guarda tu trabajo antes de cerrarlas.");
        foreach (var drive in new[] { "C:", "D:" })
            Evaluate(series[drive].Where(x => x.HasValue).Select(x => x!.Value).ToList(), 85, "Disco " + drive,
                "Abre Monitor de recursos para atribuir E/S por archivo y unidad.");
        var processes = new List<(string Name, long Bytes)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    processes.Add((p.ProcessName, p.WorkingSet64));
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        token.ThrowIfCancellationRequested();
        var reading = new PerformanceReading(DateTimeOffset.Now, Mean(cpus, seconds), Mean(memories, seconds), Mean(disks, seconds),
findings.ToArray(), processes.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g => (Name: g.Key, Bytes: g.Sum(p => p.Bytes),
Count: g.Count())).OrderByDescending(p => p.Bytes).Take(8).Select(p =>
$"{p.Name} ({p.Count}): {p.Bytes / 1048576d:N0} MB residentes (suma)").ToArray(), cpuProcesses, series.Select(x => new MetricSeries(x.Key,
            x.Value.ToArray())).ToArray(), io);
        LocalDatabase.Default.Write("performance-review", History().Prepend(reading).Take(60).ToArray());
        return reading;
    }
    internal static Dictionary<(int Id, long Start), (string Name, double Seconds)> ProcessTimes()
    {
        var result = new Dictionary<(int, long), (string, double)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    result[(p.Id, p.StartTime.ToUniversalTime().Ticks)] = (p.ProcessName, p.TotalProcessorTime.TotalSeconds);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (NotSupportedException) { }
            }
        }
        return result;
    }
    internal static string Compare(PerformanceReading before, PerformanceReading after)
    {
        string Delta(string label, double? a, double? b) => a is double x &&
            b is double y ? $"{label}: {x:N1}% a {y:N1}% ({y - x:+0.0;-0.0;0.0} puntos porcentuales)" : label + ": datos incompletos";
        return string.Join(Environment.NewLine, Delta("CPU", before.Cpu, after.Cpu), Delta("RAM", before.Memory, after.Memory),
            Delta("Disco C/D", before.Disk, after.Disk), "Variación observada; no demuestra causalidad. Compara cargas equivalentes.");
    }
    private static double? Mean(List<double> values, int expected) => values.Count == expected ? values.Average() : null;
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
    internal static Dictionary<(int Id, long Start), (string Name, ulong Bytes)> IoTimes()
    {
        var result = new Dictionary<(int, long), (string, ulong)>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (GetProcessIoCounters(p.Handle, out var io))
                        result[(p.Id, p.StartTime.ToUniversalTime().Ticks)] = (p.ProcessName, io.ReadBytes + io.WriteBytes);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (NotSupportedException) { }
            }
        return result;
    }
}
