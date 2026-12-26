using System.Diagnostics;
using System.IO;
using System.Security.Principal;

using ConfigMiPC.Core;

namespace ConfigMiPC.Modules;

internal sealed class GuardianEngine : IDisposable
{
    private readonly Action<int> shutdown;
    private readonly CancellationTokenSource stop = new();
    private readonly List<FileSystemWatcher> watchers = [];
    private Mutex? mutex;
    private readonly IGuardianTray tray;
    private readonly SynchronizationContext context;
    private GuardianCycleTimer? timer;
    private GuardianState state = new();
    private DateTimeOffset nextSpace = DateTimeOffset.MinValue;
    private DateTimeOffset nextDisk = DateTimeOffset.MinValue, nextApps = DateTimeOffset.MinValue, nextAudit = DateTimeOffset.MinValue,
        nextWatch = DateTimeOffset.MinValue;
    private int dirty = 1, highCpuSamples;
    private TimeSpan? previousCpu;
    private readonly Stopwatch sessionClock = Stopwatch.StartNew();
    private TimeSpan previousSampleElapsed;
    private string? intervalMode;
    private DateTimeOffset lastModeObservation;
    private bool mixedMode;
    private readonly GuardianEvents fileEvents = new();
    private DiskActivityProbe? diskProbe;
    private DateTimeOffset nextUsage = DateTimeOffset.MinValue;
    private DateTimeOffset nextEventReview = DateTimeOffset.MinValue;
    private DateTimeOffset nextMaintenance = DateTimeOffset.MinValue, nextCheckpoint = DateTimeOffset.MinValue;
    private string[]? lastAuditedRoots;
    private bool running, disposed, ownsMutex, measuring;
    private OptimizationRating[]? cycleFeedback;
    private DateTimeOffset nextGamingRecovery = DateTimeOffset.MinValue, nextReview = DateTimeOffset.Now.AddMinutes(5), nextMemory = DateTimeOffset.MinValue;
    private readonly Queue<CareNotice> waiting = new();
    private readonly MemoryWatch memoryWatch = new();
    private const string BaselineKey = "slow-baseline", NoticeKey = "guardian-notices";
    private SlowWatch slow = new(new());
    private DateTimeOffset nextOptimization = DateTimeOffset.MinValue;
    private bool? lastAc;
    private Dictionary<string, AuditItem> pending = new(StringComparer.OrdinalIgnoreCase);
    internal GuardianEngine(Action<int> shutdown, IGuardianTray tray, SynchronizationContext context)
    {
        this.shutdown = shutdown;
        this.tray = tray;
        this.context = context;
    }
    internal void Start()
    {
        try
        {
            var sid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidOperationException("Cuenta no identificada.");
            mutex = new Mutex(false, @"Local\ConfigMiPC.Guardian." + sid);
            try
            {
                ownsMutex = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException) { ownsMutex = true; }
            if (!ownsMutex || !GuardianStore.Settings().Enabled)
            {
                shutdown(0);
                return;
            }
            // El vigilante cede el paso a todo lo demás.
            using (var self = Process.GetCurrentProcess())
                self.PriorityClass = ProcessPriorityClass.BelowNormal;
            slow = new(LocalDatabase.Default.Read<SlowBaseline>(BaselineKey) ?? new());
            state = GuardianStore.State();
            state.GuardianSessionStarted = DateTimeOffset.Now;
            state.GuardianSessionCpuPercent = null;
            state.GuardianCpuPercent = null;
            state.GuardianSamples = 0;
            state.GuardianPeakSampledBytes = 0;
            state.GuardianModes = [];
            lastAuditedRoots = state.LastAuditRoots;
            fileEvents.Restore(state.PendingEvents, DateTimeOffset.UtcNow);
            tray.Start(page => GuardianStore.Launch(false, page), () =>
            {
                using var lease = OperationGate.Enter();
                var s = GuardianStore.Settings();
                GuardianStore.SaveSettings(s with
                {
                    Paused = !s.Paused
                });
            }, () =>
            {
                using var lease = OperationGate.Enter();
                GuardianStore.Disable();
                shutdown(0);
            });
            timer = new GuardianCycleTimer(context, Tick, 10000);
            timer.Start();
            _ = Tick();
        }
        catch (Exception ex) { try { state.Error = ex.Message; state.Status = "No iniciado"; state.Heartbeat = DateTimeOffset.MinValue;
            if (ownsMutex) GuardianStore.SaveState(state); } catch { } shutdown(1); }
    }
    private void Notice(string body, bool urgent, string? page = null)
    {
        if (!GuardianStore.Settings().Notifications || Busy())
            return;
        var log = LocalDatabase.Default.Read<NoticeLog>(NoticeKey) ?? new();
        var now = DateTimeOffset.Now;
        if (!NoticePolicy.Allows(log, now, urgent))
            return;
        LocalDatabase.Default.Write(NoticeKey, NoticePolicy.Mark(log, now, urgent));
        tray.Notify("ConfigMiPC", body, page);
    }
    // Antes que cualquier otra revisión: el juego tiene prioridad aunque la ventana esté trabajando.
    private void Game(GuardianSettings s)
    {
        try
        {
            if (GameBoostRuntime.Tick(!s.Paused) != GameBoostEvent.Started || !s.Notifications || GamingSession.RecordingRunning())
                return;
            var heavy = GamingApplications.Closable().Where(a => a.MemoryMB >= 300).ToArray();
            if (heavy.Length > 0)
                tray.Notify("Modo juego activado", (heavy.Length == 1 ? heavy[0].Name + " está usando recursos." : $"{heavy.Length} programas están usando recursos.") +
                    " Pulsa aquí para cerrarlos.", "juegos");
        }
        catch (Exception ex) { state.Error = "Modo juego: " + ex.Message; }
    }
    // Mide la partida fuera del hilo del icono. Si una medida tarda, la siguiente espera.
    private async Task Match(GuardianSettings s)
    {
        if (measuring || s.Paused)
            return;
        measuring = true;
        try
        {
            var report = await Task.Run(MatchRuntime.Tick);
            if (report is not null && s.Notifications && !disposed && MatchRuntime.Notice(report) is string text)
                tray.Notify(report.Game + " · " + report.Duration, text, "inicio");
        }
        catch (Exception ex) { state.Error = "Partida: " + ex.Message; }
        finally { measuring = false; }
    }
    private void Add(string kind, string message, string? path = null, string? destination = null, long bytes = 0, DateTime? modifiedUtc = null)
    {
        var now = DateTimeOffset.Now;
        var alert = new GuardianAlert(now, kind, message, path, destination, bytes, modifiedUtc);
        if (RecommendationPolicy.Optional(alert) && RecommendationPolicy.Dismissed(alert, cycleFeedback ??= OptimizationFeedback.Read()))
            return;
        if (state.Alerts.Any(a => a.Date > now.AddHours(-24) && a.Kind == kind && RecommendationPolicy.Equivalent(a, alert)))
            return;
        state.NotificationPending = true;
        state.Alerts = state.Alerts.Prepend(alert).Where(a => a.Date > now.AddDays(-30)).Take(200).ToArray();
    }
    private async Task Tick()
    {
        if (running || disposed)
            return;
        try
        {
            var current = GuardianStore.Settings();
            if (!current.Enabled)
            {
                shutdown(0);
                return;
            }
            Game(current);
            _ = Match(current);
        }
        catch (Exception ex) { state.Error = ex.Message; }
        IDisposable? lease = null;
        try
        {
            lease = OperationCoordinator.TryBeginBackground();
        }
        catch (Exception) { return; }
        if (lease is null)
            return;
        using var operation = lease;
        running = true;
        string mode = "Mixto/no confirmado";
        try
        {
            var s = GuardianStore.Settings();
            if (!s.Enabled)
            {
                shutdown(0);
                return;
            }
            var now = DateTimeOffset.Now;
            cycleFeedback = null;
            var previous = state.Alerts.FirstOrDefault();
            var ruleSettings = RuleStore.Load();
            if (now >= nextMaintenance)
            {
                state.Alerts = state.Alerts.Where(a => a.Date > now.AddDays(-30)).Take(200).ToArray();
                nextMaintenance = now.AddHours(1);
            }
            state.Error = "";
            state.Status = s.Paused ? "Pausado" : "Activo";
            if (now >= nextGamingRecovery)
            {
                nextGamingRecovery = now.AddMinutes(1);
                try
                {
                    if (await GamingTuning.RestoreEnded(stop.Token))
                        Add("Gaming", "Ajustes de sesión finalizada revisados y restaurados cuando correspondía.");
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { Add("Gaming", "Restauración pendiente: " + ex.Message); }
            }
            if (!s.Paused)
            {
                // RC14: mantener los ajustes autorizados. Lectura ligera de energía; el motor aplaza con batería, juego u OBS.
                var ac = WindowsPowerPlatform.Instance.OnAcPower();
                if (ac == true && lastAc == false)
                    nextOptimization = DateTimeOffset.MinValue;
                lastAc = ac;
                if (now >= nextOptimization && !OperationCoordinator.UserWaiting())
                {
                    nextOptimization = now + OptimizationRuntime.GuardianInterval;
                    try
                    {
                        var run = OptimizationRuntime.Default.Maintain(stop.Token, OptimizationRuntime.GuardianInterval);
                        if (run is { Changes.Length: > 0 })
                        {
                            Add("Optimización", run.Message);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { state.Error = "Optimización automática no completada: " + ex.Message; }
                }
            }
            if (s.Paused)
            {
                mode = "Multimedia/pausa";
                timer!.Interval = 30000;
                diskProbe?.Dispose();
                diskProbe = null;
                ClearWatchers();
                fileEvents.Clear();
                nextWatch = DateTimeOffset.MinValue;
                Interlocked.Exchange(ref dirty, 1);
                return;
            }
            var game = GameList.Running();
            bool recording = Recording();
            var busy = game is not null || recording;
            var profile = ProfileService.Load();
            var quiet = busy || profile.Name is "Gaming" or "Multimedia";
            // Límite de consumo propio: si supera el 1 % de media, trabaja con menos frecuencia.
            timer!.Interval = sessionClock.Elapsed > TimeSpan.FromMinutes(10) && state.GuardianSessionCpuPercent > 1 ? 60000 : quiet ? 30000 : 15000;
            if (!OperationCoordinator.UserWaiting() && now >= nextSpace)
            {
                nextSpace = now.AddMinutes(quiet ? 2 : 1);
                MeasureDisks(s, now);
            }
            if (quiet && watchers.Count > 0)
            {
                ClearWatchers();
                nextWatch = DateTimeOffset.MinValue;
                Add("Vigilancia", "Vigilancia de archivos suspendida durante juego o grabación; los cambios de ese intervalo pueden requerir revisión posterior.");
            }
            if (quiet && diskProbe is not null)
            {
                diskProbe.Dispose();
                diskProbe = null;
            }
            if (!quiet && !OperationCoordinator.UserWaiting() && now >= nextUsage)
            {
                nextUsage = now.AddSeconds(30);
                var key = GuardianUsage.Observe(state.Apps);
                if (key is not null)
                    state.Usage = state.Usage.Where(x => x.Key != key).Prepend(new UsageObservation(key, now)).Take(5000).ToArray();
            }
            if (!quiet)
                diskProbe ??= new DiskActivityProbe();
            var disk = quiet ? null : diskProbe?.Sample();
            state.DiskBusyPercent = disk;
            var cpu = quiet ? null : await PerformanceService.Cpu(stop.Token, 250);
            var memory = quiet ? null : PerformanceService.MemoryLoad();
            mode = game is not null && !recording ? "Gaming" : quiet ? "Multimedia/pausa" : cpu is < 10 && memory is < 80 &&
                disk is < 10 ? "Reposo" : cpu.HasValue && memory.HasValue && disk.HasValue ? "Trabajo normal" : "Mixto/no confirmado";
            if (slow.Observe(cpu, memory) is string slowReason)
                Notice(slowReason, true);
            if (!quiet && now >= nextMemory)
            {
                nextMemory = now.AddMinutes(5);
                if (memoryWatch.Observe(ProcessTable.Memory().Where(p => !GamingApplications.FromWindows(p.Key) && p.Key != "ConfigMiPC").ToDictionary(p => p.Key, p => p.Value), now) is { } swollen)
                    waiting.Enqueue(new("memoria-" + swollen.Process, $"{GamingApplications.Friendly(swollen.Process)} usa cada vez más memoria ({OneClick.SizeText(swollen.Bytes)}). Ciérralo y vuelve a abrirlo.", "inicio", false));
            }
            // Los avisos salen cuando vuelves al PC, de uno en uno y nunca jugando.
            if (!quiet && waiting.Count > 0 && UserIdle.Time() < TimeSpan.FromSeconds(45))
            {
                var notice = waiting.Dequeue();
                Notice(notice.Text, notice.Urgent, notice.Page);
            }
            state.Habits = GuardianHabits.Observe(state.Habits, now, quiet, cpu, memory, disk);
            highCpuSamples = cpu is >= 85 ? Math.Min(3, highCpuSamples + 1) : 0;
            if (busy || profile.Name is "Gaming" or "Multimedia" || PerformanceService.LowBattery() || highCpuSamples >= 1 || memory is >= 85 || disk is >= 80)
            {
                state.Status = "Activo · análisis intensivo pospuesto por perfil, juego, grabación, batería o carga alta";
            }
            else
            {
                if (!YieldToUserOrGame() && now >= nextDisk)
                {
                    nextDisk = now.AddMinutes(5);
                    ReviewRoutes();
                    Maintenance(now);
                }
                if (!YieldToUserOrGame() && now >= nextWatch)
                {
                    nextWatch = now.AddMinutes(5);
                    var roots = AuditService.WatchRoots(stop.Token);
                    if (!roots.SequenceEqual(state.Roots, StringComparer.OrdinalIgnoreCase) || watchers.Count == 0)
                    {
                        RebuildWatchers(roots);
                        state.Roots = roots;
                        Interlocked.Exchange(ref dirty, 1);
                        Add("Rutas", "Ubicaciones personales vigiladas actualizadas.");
                    }
                }
                if (!YieldToUserOrGame() && now >= nextEventReview)
                {
                    nextEventReview = now.AddSeconds(30);
                    if (fileEvents.TakeOverflow())
                    {
                        Interlocked.Exchange(ref dirty, 1);
                        Add("Vigilancia", "Cola de cambios llena; se realizará reconciliación limitada.");
                    }
                    foreach (var burst in fileEvents.TakeBursts(DateTimeOffset.UtcNow))
                        Add("Acumulación posible", $"Se observaron {burst.Value} rutas nuevas distintas en una carpeta en cinco minutos. Revisar origen; no implica malware.", burst.Key);
                    var policy = ruleSettings;
                    var changes = await Task.Run(() => fileEvents.Review(state.Roots, policy, s.MinimumFileMB, DateTimeOffset.UtcNow, stop.Token), stop.Token);
                    foreach (var item in changes)
                        Recommend(item, policy, "Archivo nuevo o modificado detectado por evento");
                }
                if (!YieldToUserOrGame() && now >= nextApps)
                {
                    nextApps = now.AddMinutes(30);
                    var found = await Task.Run(() => GuardianInventory.Read(stop.Token), stop.Token);
                    if (state.Apps is not null)
                    {
                        var old = state.Apps.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
                        string? target = null;
                        try
                        {
                            target = PreferredPaths.Target().Root;
                        }
                        catch { }
                        foreach (var a in found.Where(a => !old.TryGetValue(a.Key, out var b) || b.Version != a.Version ||
                            b.Location != a.Location || b.ExecutableHint != a.ExecutableHint).Take(30))
                        {
                            var row = ProgramLocations.Describe(a, Path.GetPathRoot(Environment.SystemDirectory)!, target);
                            if ((cycleFeedback ??= OptimizationFeedback.Read()).Any(x => x.Category == "Ubicación de programa" &&
                                x.Subject == ProgramLocations.PreferenceKey(row) && x.Verdict == "Útil"))
                                continue;
                            Add("Programas", $"Instalación o cambio registrado: {a.Name} {a.Version}. {row.Status}: {row.Location}. {row.Advice}",
                                row.Location);
                        }
                    }
                    if (state.Apps is not null)
                    {
                        var currentKeys = found.Select(a => a.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        foreach (var removed in state.Apps.Where(a => !currentKeys.Contains(a.Key)).Take(30))
                            Add("Desinstalación posible",
                                $"Ya no se encuentra {removed.Name} en el inventario. ¿Quieres revisar posibles residuos? No se eliminará nada automáticamente.", removed.Location);
                    }
                    state.Apps = found;
                    state.LastInventory = DateTimeOffset.Now;
                    var installed = found.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    state.Usage = state.Usage.Where(x => installed.Contains(x.Key)).ToArray();
                }
                if (!YieldToUserOrGame() && s.DailyUpdates && cpu is < 50 && memory is < 80 && disk is < 50 &&
                    (state.LastUpdateAttempt is null || state.LastUpdateAttempt.Value.LocalDateTime.Date < now.LocalDateTime.Date))
                {
                    state.LastUpdateAttempt = now;
                    state.UpdateReviewStatus = "Consulta iniciada; resultado pendiente";
                    GuardianStore.SaveState(state);
                    using var budget = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    budget.CancelAfter(TimeSpan.FromSeconds(20));
                    try
                    {
                        var query = PackageCenter.List("winget", true, budget.Token);
                        while (!query.IsCompleted)
                        {
                            await Task.WhenAny(query, Task.Delay(1000));
                            if (!query.IsCompleted && (stop.IsCancellationRequested || YieldToUserOrGame()))
                                budget.Cancel();
                        }
                        var raw = await query;
                        budget.Token.ThrowIfCancellationRequested();
                        if (!PackageCenter.Success(raw) && !PackageCenter.Absent(raw))
                            throw new IOException("WinGet no confirmó la consulta.");
                        var rows = PackageCenter.Parse(raw, "winget").Take(200).ToArray();
                        state.AvailableUpdates = rows;
                        state.UpdateReviewStatus = rows.Length + " paquetes reconocidos; inventario parcial.";
                        if (rows.Length > 0)
                            Add("Actualizaciones", $"{rows.Length} paquetes WinGet reconocidos con actualización disponible. Consulta las actualizaciones desde las aplicaciones o fuentes oficiales.");
                    }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested) { state.UpdateReviewStatus = "Consulta aplazada por actividad prioritaria o límite de tiempo."; }
                    catch (Exception ex) when (ex is not OperationCanceledException) { state.UpdateReviewStatus = "Consulta no confirmada: " + ex.Message; }
                    GuardianStore.SaveState(state);
                }
                // La revisión completa espera a que nadie esté usando el PC; si pasa una hora, se hace igual en un momento tranquilo.
                if (!YieldToUserOrGame() && now >= nextReview && cpu is < 40 && memory is < 85 && disk is < 40 &&
                    (UserIdle.Time() >= TimeSpan.FromMinutes(2) || now >= nextReview.AddHours(1)))
                {
                    nextReview = now.AddHours(6);
                    var memoryOfCare = LocalDatabase.Default.Read<CareMemory>(Care.Key) ?? CareMemory.Empty;
                    var facts = await Task.Run(() => Care.Read(OneClick.Review(stop.Token, 10, YieldToUserOrGame), state.Disks, stop.Token), stop.Token);
                    var (notices, next) = Care.Decide(facts, memoryOfCare, now);
                    LocalDatabase.Default.Write(Care.Key, next);
                    foreach (var notice in notices)
                        waiting.Enqueue(notice);
                    var (level, text) = Care.Status(facts);
                    tray.Status(level, text);
                }
                var anomalyDue = state.LastAnomalyAttempt is null || state.LastAnomalyAttempt.Value.LocalDateTime.Date < now.LocalDateTime.Date;
                if (!YieldToUserOrGame() && anomalyDue && cpu is < 10 && memory is < 80 && disk is < 10)
                {
                    state.LastAnomalyAttempt = now;
                    var review = await Task.Run(() => StorageAnomalies.Capture(stop.Token, YieldToUserOrGame), stop.Token);
                    if (review.Findings.Length > 0)
                        Add("Cambios de almacenamiento",
                            $"{review.Findings.Length} observaciones de carpetas o atributos (detalle limitado). Consulta la revisión; no implica malware.");
                }
                var intervalDue = state.LastAudit is null || state.LastAudit.Value.LocalDateTime.Date < now.LocalDateTime.Date;
                if (!YieldToUserOrGame() && now >= nextAudit && intervalDue && cpu is < 50 && memory is < 80 && disk is < 50)
                {
                    nextAudit = now.AddMinutes(5);
                    Interlocked.Exchange(ref dirty, 0);
                    var result = await Task.Run(() => AuditService.Scan(stop.Token, null, 10, YieldToUserOrGame), stop.Token);
                    Reconcile(result, s, ruleSettings);
                }
            }
            if (state.Alerts.FirstOrDefault() != previous)
                state.NotificationPending = true;
            state.NotificationPending = false;
            if (state.SpaceLevel is "CRÍTICO" or "ALERTA")
                Notice("El disco del sistema se está llenando. Pulsa para liberar espacio.", true, "espacio");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { state.Error = ex.Message; state.Status = "Activo · revisión requerida"; }
        finally
        {
            var observed = DateTimeOffset.Now;
            if (intervalMode is not null && (intervalMode != mode || observed - lastModeObservation > TimeSpan.FromSeconds(45)))
                mixedMode = true;
            intervalMode ??= mode;
            lastModeObservation = observed;
            if (!disposed && observed >= nextCheckpoint)
            {
                state.Heartbeat = DateTimeOffset.Now;
                using (var self = Process.GetCurrentProcess())
                {
                    var total = self.TotalProcessorTime;
                    var elapsed = sessionClock.Elapsed;
                    if (previousCpu is TimeSpan prior)
                    {
                        state.GuardianCpuPercent = GuardianTelemetry.Cpu(total - prior, elapsed - previousSampleElapsed, Environment.ProcessorCount);
                        state.GuardianModes = GuardianTelemetry.Add(state.GuardianModes, mixedMode ? "Mixto/no confirmado" : intervalMode ??
                            "Mixto/no confirmado", total - prior, elapsed - previousSampleElapsed, Environment.ProcessorCount, self.WorkingSet64);
                    }
                    intervalMode = mode;
                    mixedMode = false;
                    state.GuardianSessionCpuPercent = GuardianTelemetry.Cpu(total, elapsed, Environment.ProcessorCount);
                    previousCpu = total;
                    previousSampleElapsed = elapsed;
                    state.GuardianWorkingSetBytes = self.WorkingSet64;
                    state.GuardianPeakSampledBytes = Math.Max(state.GuardianPeakSampledBytes, state.GuardianWorkingSetBytes);
                    state.GuardianSamples++;
                }
                try
                {
                    state.PendingEvents = fileEvents.Snapshot();
                    GuardianStore.SaveState(state);
                    LocalDatabase.Default.Write(BaselineKey, slow.Baseline);
                    nextCheckpoint = DateTimeOffset.Now.AddSeconds(60);
                }
                catch (Exception ex) { state.Error = ex.Message; }
            }
            running = false;
        }
    }
    private static string InstallationLocation(string location)
    {
        if (string.IsNullOrWhiteSpace(location) || !Path.IsPathFullyQualified(location))
            return "Ubicación sin confirmar.";
        var root = Path.GetPathRoot(location);
        return string.Equals(root, Path.GetPathRoot(Environment.SystemDirectory),
            StringComparison.OrdinalIgnoreCase) ? "En unidad del sistema; revisar traslado mediante método oficial si es compatible." : "Fuera del sistema; verificar unidad preferida. No trasladar directamente.";
    }
    private void ReviewRoutes()
    {
        var paths = new Dictionary<string, string>();
        foreach (var route in DownloadService.Routes)
        {
            try
            {
                var path = DownloadService.Current(route.Name);
                paths[route.Name] = path;
                if (state.KnownPaths?.TryGetValue(route.Name, out var previous) == true && !string.Equals(previous, path, StringComparison.OrdinalIgnoreCase))
                    Add("Rutas", "Cambió la carpeta " + route.Label + ". Revisar ubicación.", path);
            }
            catch (Exception ex) { Add("Rutas", "No se pudo comprobar " + route.Label + ": " + ex.Message); }
        }
        state.KnownPaths = paths;
        var download = paths.GetValueOrDefault("Downloads");
        var npm = CacheService.Current("npm");
        var pip = CacheService.Current("pip");
        if (state.PathsInitialized)
        {

            if (!string.Equals(npm, state.NpmCache, StringComparison.OrdinalIgnoreCase))
                Add("Caché", "Cambió la variable de caché npm.", npm);
            if (!string.Equals(pip, state.PipCache, StringComparison.OrdinalIgnoreCase))
                Add("Caché", "Cambió la variable de caché pip.", pip);
        }
        var cacheVariables = CacheService.Tools.ToDictionary(t => t, t => CacheService.Current(t));
        if (state.CacheVariables is not null)
            foreach (var (tool, value) in cacheVariables.Where(x => x.Key is not ("npm" or "pip")))
                if (state.CacheVariables.TryGetValue(tool, out var prior) && !string.Equals(prior, value, StringComparison.OrdinalIgnoreCase))
                    Add("Caché", "Cambió la variable de usuario " + CacheService.Variable(tool) + ". Revisar destino.", value);
        state.CacheVariables = cacheVariables;
        state.DownloadPath = download;
        state.NpmCache = npm;
        state.PipCache = pip;
        state.PathsInitialized = true;
        if (!YieldToUserOrGame())
            foreach (var check in DestinationVerification.Read().Where(x => x.Alert))
                Add("Destino cambiado", check.Name + ": " + check.Status + ". " + check.Detail, check.Actual, check.Expected);
    }
    private void Maintenance(DateTimeOffset now)
    {
        if (state.LastWeeklyReview is null || now - state.LastWeeklyReview.Value >= TimeSpan.FromDays(7))
        {
            Add("Mantenimiento", "Revisión semanal: consulta espacio, temporales, rutas, programas y actualizaciones. No se ejecuta limpieza.");
            state.LastWeeklyReview = now;
        }
        if (state.LastMonthlyReview is null || now - state.LastMonthlyReview.Value >= TimeSpan.FromDays(30))
        {
            Add("Mantenimiento", "Revisión mensual: comprueba salud de discos, estado de almacenamiento y respaldos independientes.");
            state.LastMonthlyReview = now;
        }
    }
    private void MeasureDisks(GuardianSettings s, DateTimeOffset now)
    {
        var volumes = VolumeService.Read();
        var system = volumes.FirstOrDefault(v => v.IsSystem);
        if (system is null)
        {
            state.SpaceLevel = "No disponible";
            return;
        }
        double gb = system.FreeBytes / 1073741824d;
        var level = AdaptiveSpaceLevel(system.FreeBytes, system.TotalBytes);
        if (level != state.SpaceLevel && level is "CRÍTICO" or "ALERTA" or "PRECAUCIÓN")
            Add("Almacenamiento", $"{system.Root}: {gb:N1} GB libres. Estado {level}. Revisar auditoría.");
        state.SpaceLevel = level;
        foreach (var v in volumes.Where(v => !v.IsSystem && v.FreeBytes < 20L * 1073741824))
            Add("Almacenamiento", $"Unidad secundaria {v.Root} con menos de 20 GB libres. Revisar antes de instalar o trasladar.");
        if (system.Serial is not null)
        {
            var current = new GuardianDisk(now, system.Root, system.Serial, system.FreeBytes, system.TotalBytes);
            var growth = SystemStorageReview.Growth(state.Disks, current);
            if (growth >= 2L * 1073741824 && !state.Alerts.Any(x => x.Kind == "Crecimiento de C" && x.Date > now.AddHours(-1)))
                Add("Crecimiento de C", $"La unidad del sistema perdió {growth / 1073741824d:N1} GiB en hasta 15 minutos. Revisar ocupación; origen no confirmado.", system.Root);

        }
        state.Disks = volumes.Where(v => v.Serial is not null).Select(v => new GuardianDisk(now, v.Root, v.Serial!, v.FreeBytes, v.TotalBytes))
            .Concat(state.Disks).Where(d => d.Date >= now.AddDays(-7)).OrderByDescending(d => d.Date).Take(2016).ToArray();
    }
    private void Reconcile(AuditResult r, GuardianSettings s, RuleSettings policy)
    {
        var valid = r.Largest.Where(x => !RuleStore.Excluded(x.Path, policy) && policy.Level != 1 && (RuleStore.Match(x, policy) is not null ||
            x.Bytes >= Math.Clamp(s.MinimumFileMB, 10, 10000) * 1048576L) &&
            x.Assessment.StartsWith("Revisar posible traslado", StringComparison.Ordinal)).ToDictionary(x => x.Path, StringComparer.OrdinalIgnoreCase);
        var previous = state.Files?.GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(),
            StringComparer.OrdinalIgnoreCase);
        var next = new Dictionary<string, AuditItem>(StringComparer.OrdinalIgnoreCase);
        if (previous is not null)
            foreach (var (path, item) in valid)
            {
                if (pending.TryGetValue(path, out var candidate) && candidate.Bytes == item.Bytes && candidate.Modified == item.Modified &&
                    item.Modified.ToUniversalTime() < DateTime.UtcNow.AddMinutes(-2))
                {
                    Recommend(item, policy, "Archivo nuevo en la muestra o modificado");
                }
                else if (pending.ContainsKey(path) || !previous.TryGetValue(path, out var old) || old.Bytes != item.Bytes || old.Modified != item.Modified)
                    next[path] = item;
            }
        pending = next;
        if (!r.Limited && !state.AuditPartial && state.AuditedBytes is long prior && lastAuditedRoots is not null &&
            r.Roots.SequenceEqual(lastAuditedRoots, StringComparer.OrdinalIgnoreCase) && r.Bytes - prior >= 1073741824L)
            Add("Crecimiento", "El alcance personal auditado creció al menos 1 GB lógico respecto a la última medición.");
        lastAuditedRoots = r.Roots;
        state.LastAuditRoots = r.Roots;
        state.Files = r.Largest;
        state.AuditedBytes = r.Bytes;
        state.AuditPartial = r.Limited;
        state.LastAudit = r.Date;
    }
    internal static string AdaptiveSpaceLevel(long free, long total)
    {
        return SystemStorageReview.Level(free, total);
    }
    internal static string SpaceLevel(double gb, int alertGB)
    {
        var threshold = Math.Clamp(alertGB, 20, 100);
        return gb < 10 ? "CRÍTICO" : gb < 20 ? "ALERTA" : gb < threshold ? "PRECAUCIÓN" : gb < Math.Max(40, threshold) ? "NORMAL" : "ÓPTIMO";
    }
    private void Recommend(AuditItem item, RuleSettings policy, string origin)
    {
        if (policy.Level == 1 || RuleStore.Excluded(item.Path, policy))
            return;
        var rule = RuleStore.Match(item, policy);
        var dest = GuardianEvents.ProposedFolder(PreferenceStore.Load());
        Add("Archivo", rule is not null && policy.Level >= 3 ? $"Regla recordada ({rule.Extension}): revisar traslado asistido." : $"{origin}: {item.Category}. Revisar traslado; no verificado.", item.Path, dest, item.Bytes, item.Modified.ToUniversalTime());
    }
    private static bool Recording() => GamingSession.RecordingRunning();
    private static bool YieldToUserOrGame() => OperationCoordinator.UserWaiting() || Busy();
    private static bool Busy() => GamingSession.KnownGameOrRecordingRunning();
    private void RebuildWatchers(string[] roots)
    {
        ClearWatchers();
        foreach (var root in roots)
        {
            FileSystemWatcher? w = null;
            try
            {
                w = new FileSystemWatcher(root) { IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Created += (_, e) => { fileEvents.Created(e.FullPath); fileEvents.Signal(e.FullPath); Interlocked.Exchange(ref dirty, 1); };
                w.Changed += (_, e) => { fileEvents.Signal(e.FullPath); Interlocked.Exchange(ref dirty, 1); };
                w.Deleted += (_, _) => Interlocked.Exchange(ref dirty, 1);
                w.Renamed += (_, e) => { fileEvents.Signal(e.FullPath); Interlocked.Exchange(ref dirty, 1); };
                w.Error += (_, _) => { fileEvents.MarkOverflow(); Interlocked.Exchange(ref dirty, 1); };
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { w?.Dispose(); Add("Vigilancia",
                "No se pudo vigilar una ubicación; se usará auditoría periódica.", root); }
        }
    }
    private void ClearWatchers()
    {
        foreach (var w in watchers)
            w.Dispose();
        watchers.Clear();
    }
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        stop.Cancel();
        timer?.Dispose();
        MatchRuntime.Pause();
        ClearWatchers();
        diskProbe?.Dispose();
        tray.Dispose();
        if (ownsMutex)
        {
            try
            {
                state.PendingEvents = fileEvents.Snapshot();
                state.Heartbeat = DateTimeOffset.MinValue;
                state.Status = "Detenido";
                GuardianStore.SaveState(state);
            }
            catch { }
            mutex?.ReleaseMutex();
        }
        mutex?.Dispose();
    }
}
