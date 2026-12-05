using System.Diagnostics;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record MonitorPoint(DateTimeOffset Date, Dictionary<string, double?> Values, string[]? Processes = null);
internal sealed record MonitorStats(string Name, long Valid, long Missing, double? Last, double? Min, double? Max, double? Mean, double? Median, double? P95, long HighSamples, double HighSeconds, double LongestHighSeconds, double LongestCorrelatedSeconds = 0);
internal sealed record MonitorSession(Guid Id, DateTimeOffset Started, DateTimeOffset Updated, string State, int Interval, int? DurationSeconds, long Samples, MonitorStats[] Metrics, MonitorPoint[] Recent, string[] Processes, string? Error = null, double ActiveSeconds = 0);
internal sealed class MetricAccumulator(string name)
{
    private long valid, missing, high;
    private double total, above, longest, streak, correlated, correlatedLongest;
    private double? last, min, max;
    private readonly long[] bins = new long[101];
    private bool IsPercent => name is "CPU" or "RAM" or "C:" or "D:" or "ConfigMiPC CPU" or "GPU NVIDIA" or "GPU Intel" or "GPU NVIDIA motor" or "Batería %";
    internal void Add(double? value, double seconds, bool correlate = false)
    {
        if (value is not double v || !double.IsFinite(v) || v < 0 || IsPercent && v > 100)
        {
            missing++;
            last = null;
            streak = correlated = 0;
            return;
        }
        valid++;
        last = v;
        min = min is double a ? Math.Min(a, v) : v;
        max = max is double b ? Math.Max(b, v) : v;
        total += v;
        if (IsPercent)
        {
            bins[(int)Math.Round(v)]++;
            if (v >= 85 && name != "Batería %")
            {
                high++;
                above += seconds;
                streak += seconds;
                longest = Math.Max(longest, streak);
                if (correlate)
                {
                    correlated += seconds;
                    correlatedLongest = Math.Max(correlatedLongest, correlated);
                }
                else
                    correlated = 0;
            }
            else
                streak = correlated = 0;
        }
    }
    private double? Quantile(double q)
    {
        if (!IsPercent || valid == 0)
            return null;
        long rank = (long)Math.Ceiling(q * valid), sum = 0;
        for (int i = 0; i < bins.Length; i++)
        {
            sum += bins[i];
            if (sum >= rank)
                return i;
        }
        return null;
    }
    internal void BreakStreak() => streak = correlated = 0;
    internal MonitorStats Read() => new(name, valid, missing, last, min, max, valid > 0 ? total / valid : null, Quantile(.5), Quantile(.95), high, above, longest, correlatedLongest);
}
internal sealed class ContinuousMonitor(LocalDatabase? database = null)
{
    private readonly LocalDatabase db = database ?? LocalDatabase.Default;
    private const string Key = "continuous-monitor-rc13";
    private readonly object gate = new();
    private CancellationTokenSource? cts;
    private Task? task;
    private MonitorSession? snapshot;
    private bool paused;
    private bool loaded;
    private static readonly string[] Names = ["CPU", "RAM", "C:", "D:", "C: latency", "D: latency", "C: read", "C: write", "D: read", "D: write", "CPU MHz", "CPU performance", "ConfigMiPC CPU", "ConfigMiPC RAM MB", "Batería %", "GPU NVIDIA", "GPU NVIDIA °C", "GPU NVIDIA MHz", "GPU NVIDIA VRAM MiB", "GPU Intel", "GPU NVIDIA motor"];
    internal bool IsRunning
    {
        get
        {
            lock (gate)
                return task is { IsCompleted: false };
        }
    }
    internal bool IsPaused
    {
        get
        {
            lock (gate)
                return paused;
        }
    }
    internal MonitorSession? Current()
    {
        lock (gate)
        {
            if (!loaded)
            {
                loaded = true;
                try
                {
                    snapshot = db.Read<MonitorSession>(Key);
                    if (snapshot?.State is "Activo" or "Pausado")
                        snapshot = snapshot with
                        {
                            State = "Interrumpido; último guardado"
                        };
                }
                catch { }
            }
            return snapshot;
        }
    }
    internal static MonitorSession[] History(LocalDatabase? database = null) => (database ?? LocalDatabase.Default).Read<MonitorSession[]>("continuous-monitor-history") ?? [];
    internal void Start(int interval, int? duration)
    {
        if (interval is not (1 or 2 or 5 or 10) || duration is <= 0)
            throw new ArgumentException("Intervalo o duración inválida.");
        lock (gate)
        {
            if (task is { IsCompleted: false })
                return;
            loaded = true;
            cts?.Dispose();
            cts = new();
            paused = false;
            var token = cts.Token;
            var now = DateTimeOffset.Now;
            var id = Guid.NewGuid();
            snapshot = new(id, now, now, "Activo", interval, duration, 0, [], [], []);
            task = Task.Run(() => Run(id, now, interval, duration, token));
        }
    }
    internal void TogglePause()
    {
        lock (gate)
        {
            if (task is { IsCompleted: false })
            {
                paused = !paused;
                if (snapshot is not null)
                    snapshot = snapshot with
                    {
                        State = paused ? "Pausado" : "Activo"
                    };
            }
        }
    }
    internal async Task StopAsync()
    {
        Task? running;
        lock (gate)
        {
            cts?.Cancel();
            running = task;
        }
        if (running is not null)
            await running;
    }
    private async Task Run(Guid id, DateTimeOffset started, int interval, int? duration, CancellationToken token)
    {
        var accum = Names.ToDictionary(x => x, x => new MetricAccumulator(x));
        var recent = new Queue<MonitorPoint>();
        long samples = 0;
        double elapsed = 0;
        var processes = Array.Empty<string>();
        var lastSave = DateTimeOffset.UtcNow;
        string state = "Finalizado";
        string? error = null;
        string? saveError = null;
        MonitorSession Publish(string status)
        {
            lock (gate)
            {
                return snapshot = new(id, started, DateTimeOffset.Now, status, interval, duration, samples, accum.Values.Select(x => x.Read()).ToArray(), recent.ToArray(), processes, error ?? saveError, elapsed);
            }
        }
        void Persist(MonitorSession session)
        {
            try
            {
                db.Write(Key, session);
                saveError = null;
            }
            catch (Exception ex) { saveError = "No se pudo guardar: " + ex.GetType().Name; }
        }
        try
        {
            using var probe = new DiskActivityProbe();
            using var gpuProbe = new GpuEngineProbe();
            using var self = Process.GetCurrentProcess();
            var beforeCpu = PerformanceReview.ProcessTimes();
            var beforeIo = PerformanceReview.IoTimes();
            var processWatch = Stopwatch.StartNew();
            var oldSelf = self.TotalProcessorTime;
            using var sensorCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            Task<ComputerHealth.NvidiaSample[]>? gpuTask = null;
            var nextGpu = DateTimeOffset.UtcNow;
            bool wasPaused = false;
            while (!token.IsCancellationRequested && (duration is null || elapsed < duration.Value))
            {
                if (IsPaused)
                {
                    if (!wasPaused || DateTimeOffset.UtcNow - lastSave >= TimeSpan.FromSeconds(30))
                    {
                        var saved = Publish("Pausado");
                        Persist(saved);
                        lastSave = DateTimeOffset.UtcNow;
                    }
                    wasPaused = true;
                    await Task.Delay(500, token);
                    continue;
                }
                if (wasPaused)
                {
                    probe.Read();
                    gpuProbe.Read();
                    self.Refresh();
                    oldSelf = self.TotalProcessorTime;
                    beforeCpu = PerformanceReview.ProcessTimes();
                    beforeIo = PerformanceReview.IoTimes();
                    processWatch.Restart();
                    foreach (var accumulator in accum.Values)
                        accumulator.BreakStreak();
                    wasPaused = false;
                }
                if (gpuTask is null && DateTimeOffset.UtcNow >= nextGpu)
                {
                    gpuTask = ComputerHealth.NvidiaReading(sensorCancellation.Token);
                    nextGpu = DateTimeOffset.UtcNow.AddSeconds(15);
                }
                var sw = Stopwatch.StartNew();
                int wait = duration is int target ? Math.Max(100, Math.Min(interval * 1000, (int)Math.Ceiling((target - elapsed) * 1000))) : interval * 1000;
                var cpu = await PerformanceService.Cpu(token, wait);
                var counters = probe.Read();
                self.Refresh();
                var nowSelf = self.TotalProcessorTime;
                if (IsPaused)
                {
                    wasPaused = true;
                    oldSelf = nowSelf;
                    continue;
                }
                var span = sw.Elapsed.TotalSeconds;
                // An interrupted or suspended interval must not create false sustained load.
                bool gap = span > wait / 1000d * 2 + 1;
                double measured = gap ? 0 : Math.Min(span, wait / 1000d + 0.5);
                elapsed += measured;
                var values = Names.ToDictionary(x => x, x => counters.TryGetValue(x, out var v) ? (double?)v : null);
                values["CPU"] = cpu;
                values["RAM"] = PerformanceService.MemoryLoad();
                var gpuEngine = gpuProbe.Read();
                values["GPU Intel"] = gpuEngine.Intel;
                values["GPU NVIDIA motor"] = gpuEngine.Nvidia;
                values["ConfigMiPC CPU"] = GuardianTelemetry.Cpu(nowSelf - oldSelf, sw.Elapsed, Environment.ProcessorCount);
                oldSelf = nowSelf;
                values["ConfigMiPC RAM MB"] = self.WorkingSet64 / 1048576d;
                var battery = System.Windows.Forms.SystemInformation.PowerStatus.BatteryLifePercent;
                values["Batería %"] = battery >= 0 && battery <= 1 ? 100d * battery : null;
                if (gap)
                    foreach (var key in Names)
                        values[key] = null;
                bool gpuPoll = gpuTask is { IsCompleted: true };
                if (gpuPoll)
                {
                    var gpu = await gpuTask!;
                    gpuTask = null;
                    if (gpu.Length == 1 && !gap)
                    {
                        values["GPU NVIDIA"] = gpu[0].Usage;
                        values["GPU NVIDIA °C"] = gpu[0].Temp;
                        values["GPU NVIDIA MHz"] = gpu[0].Clock;
                        values["GPU NVIDIA VRAM MiB"] = gpu[0].MemoryUsed;
                    }
                }
                foreach (var key in Names)
                {
                    bool sensor = key is "GPU NVIDIA" or "GPU NVIDIA °C" or "GPU NVIDIA MHz" or "GPU NVIDIA VRAM MiB";
                    if (!sensor || gpuPoll)
                        accum[key].Add(values[key], sensor ? 0 : measured, (key is "C:" or "D:") && values[key + " latency"] >= 20);
                }
                samples++;
                string[]? intervalProcesses = null;
                if (processWatch.Elapsed.TotalSeconds >= 30)
                {
                    double dt = processWatch.Elapsed.TotalSeconds;
                    var nextCpu = PerformanceReview.ProcessTimes();
                    var nextIo = PerformanceReview.IoTimes();
                    var topCpu = nextCpu.Where(x => beforeCpu.TryGetValue(x.Key, out var p) && x.Value.Seconds >= p.Seconds)
                        .Select(x => (x.Value.Name, V: 100 * (x.Value.Seconds - beforeCpu[x.Key].Seconds) / dt / Environment.ProcessorCount))
                        .GroupBy(x => x.Name).Select(g => (g.Key, V: g.Sum(x => x.V))).OrderByDescending(x => x.V).Take(5).Select(x => $"{x.Key}: {x.V:N1}% CPU");
                    var topIo = nextIo.Where(x => beforeIo.TryGetValue(x.Key, out var p) && x.Value.Bytes >= p.Bytes)
                        .Select(x => (x.Value.Name, V: (x.Value.Bytes - beforeIo[x.Key].Bytes) / dt / 1048576d))
                        .GroupBy(x => x.Name).Select(g => (g.Key, V: g.Sum(x => x.V))).OrderByDescending(x => x.V).Take(5).Select(x => $"{x.Key}: {x.V:N2} MB/s E/S total");
                    var ram = new List<(string Name, long Bytes)>();
                    foreach (var process in Process.GetProcesses())
                        using (process)
                        {
                            try
                            {
                                ram.Add((process.ProcessName, process.WorkingSet64));
                            }
                            catch (InvalidOperationException) { }
                            catch (System.ComponentModel.Win32Exception) { }
                        }
                    var topRam = ram.GroupBy(x => x.Name).Select(g => (g.Key, V: g.Sum(x => x.Bytes))).OrderByDescending(x => x.V).Take(5).Select(x => $"{x.Key}: {x.V / 1048576d:N0} MB residentes");
                    processes = topCpu.Concat(topIo).Concat(topRam).ToArray();
                    intervalProcesses = processes;
                    beforeCpu = nextCpu;
                    beforeIo = nextIo;
                    processWatch.Restart();
                }
                recent.Enqueue(new(DateTimeOffset.Now, values, intervalProcesses));
                while (recent.Count > 1800)
                    recent.Dequeue();
                var current = Publish("Activo");
                if (DateTimeOffset.UtcNow - lastSave >= TimeSpan.FromSeconds(30))
                {
                    Persist(current);
                    lastSave = DateTimeOffset.UtcNow;
                }
            }
            sensorCancellation.Cancel();
            if (gpuTask is not null)
                try
                {
                    await gpuTask;
                }
                catch (OperationCanceledException) { }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { state = "Interrumpido"; error = "Monitor: " + ex.GetType().Name; }
        finally
        {
            lock (gate)
                paused = false;
            var final = Publish(state);
            Persist(final);
            try
            {
                db.Write("continuous-monitor-history", History(db).Where(x => x.Id != id).Prepend(final with
                {
                    Recent = []
                }).Take(12).ToArray());
            }
            catch (Exception ex) { saveError = "Historial no guardado: " + ex.GetType().Name; }
            if (saveError is not null)
                Publish(state);
        }
    }
    internal static string Assessment(MonitorStats? s, MonitorStats? latency = null)
    {
        if (s is null || s.Valid < 3)
            return "Sin verificar";
        if (s.Name is "C:" or "D:")
        {
            if (s.LongestCorrelatedSeconds >= 30)
                return "Saturación sostenida / revisar";
            return s.HighSamples > 0 ? "Picos observados" : "Sin saturación observada";
        }
        if (s.Name == "RAM" && s.LongestHighSeconds >= 60)
            return "Presión sostenida / revisar";
        if (s.Name == "CPU" && s.LongestHighSeconds >= 60)
            return "Carga sostenida / contexto";
        return s.HighSamples > 0 ? "Picos observados" : "Uso observado";
    }
}
