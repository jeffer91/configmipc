using System.IO;
using System.Security.Cryptography;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + message); }
static void Reject(Action work, string message) { try { work(); } catch (Exception) { Console.WriteLine("PASS: " + message); return;
    } throw new Exception(message); }
Assert(!BuildChannel.IsDevelopment && !BuildChannel.Marked([]) &&
    !BuildChannel.Marked([new System.Reflection.AssemblyMetadataAttribute(BuildChannel.MetadataKey, "false")]) &&
    BuildChannel.Marked([new System.Reflection.AssemblyMetadataAttribute(BuildChannel.MetadataKey, "true")]),
    "Solo la compilación de npm start se marca como desarrollo");
{
    // Disco C: real read-only measurement on a disposable folder.
    var diskRoot = Path.Combine(Path.GetTempPath(), "ConfigMiPC-disk-" + Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(Path.Combine(diskRoot, "a", "b"));
        File.WriteAllBytes(Path.Combine(diskRoot, "small.txt"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(diskRoot, "a", "one.bin"), new byte[1048576]);
        using (var big = new FileStream(Path.Combine(diskRoot, "a", "b", "big.iso"), FileMode.CreateNew))
            big.SetLength(150L * 1048576);
        var measured = SystemDiskAnalyzer.Measure(diskRoot, CancellationToken.None);
        Assert(measured.Files == 3 && measured.Bytes == 1000 + 1048576 + 150L * 1048576 && !measured.Partial &&
            measured.FolderSizes[Path.Combine(diskRoot, "a")].Bytes == 1048576 + 150L * 1048576 &&
            measured.LargestFiles.Single().Path == Path.Combine(diskRoot, "a", "b", "big.iso"),
            "Disco C: medición completa de tamaños, carpetas y archivos grandes");
    }
    finally { Directory.Delete(diskRoot, true); }
    // Recommendations on a synthetic layout (paths only, nothing on disk).
    const long G = 1073741824;
    var fake = @"C:\FakeDisk";
    string F(params string[] parts) => Path.Combine([fake, .. parts]);
    var local = F("Users", "me", "AppData", "Local");
    var layout = new DiskLayout(fake, F("Windows"), F("Program Files"), F("Program Files (x86)"), F("ProgramData"), F("Users", "me"), local,
        F("Users", "me", "AppData", "Roaming"), Path.Combine(local, "Temp") + "\\", [("Descargas", F("Users", "me", "Downloads"))]);
    var sizes = new Dictionary<string, DiskSize>(StringComparer.OrdinalIgnoreCase);
    void Put(string path, long bytes) => sizes[path] = new(path, bytes, 1);
    Put(F("Program Files", "Steam"), 5 * G);
    Put(F("Program Files", "Common Files"), 2 * G);
    Put(F("Users", "me", "Downloads"), 3 * G);
    Put(Path.Combine(local, "npm-cache"), 1 * G);
    Put(Path.Combine(local, "Temp"), 2 * G);
    Put(Path.Combine(local, "Microsoft"), 3 * G);
    Put(Path.Combine(local, "Microsoft", "Edge"), 1 * G);
    Put(F("Windows"), 20 * G);
    Put(F("Windows", "WinSxS"), 8 * G);
    var fakeMeasure = new DiskMeasurement(fake, 50 * G, 10, 10, 0, 0, 0, false, 1, sizes, [new(F("hiberfil.sys"), 6 * G, 1)]);
    var advice = SystemDiskAnalyzer.Build(fakeMeasure, layout, 100 * G, 10 * G, DateTimeOffset.Now);
    DiskRecommendation? Find(string title) => advice.Recommendations.FirstOrDefault(r => r.Title == title);
    Assert(Find("Juegos y lanzador: Steam") is { Action: SystemDiskAnalyzer.Move, Tool: "programas" } &&
        Find("Carpeta personal: Descargas") is { Action: SystemDiskAnalyzer.Move, Tool: "carpetas" } &&
        Find("Caché de desarrollo: npm-cache") is { Action: SystemDiskAnalyzer.Move, Tool: "caches" } &&
        Find("Temporales de tu usuario") is { Action: SystemDiskAnalyzer.Clean, Tool: "limpieza" } &&
        Find("Archivo de hibernación") is { Action: SystemDiskAnalyzer.Optimize } &&
        Find("Componentes de Windows (WinSxS)") is { Action: SystemDiskAnalyzer.Keep } &&
        advice.IsCurrent(DateTimeOffset.Now) && !advice.IsCurrent(DateTimeOffset.Now.AddDays(8)) &&
        !(advice with { Rules = 0 }).IsCurrent(DateTimeOffset.Now) &&
        advice.Recommendations.All(r => !r.Title.Contains("Common Files")) && advice.Recommendations[0].Action == SystemDiskAnalyzer.Move,
        "Disco C: clasifica qué mover, limpiar, optimizar y no tocar");
    Assert(Find("Datos y caché del navegador: Edge")?.Bytes == 1 * G && Find("Datos de aplicación: Microsoft")?.Bytes == 2 * G &&
        Find("Windows")?.Bytes == 12 * G && advice.RecoverableBytes == (5 + 3 + 1 + 2 + 6) * G && advice.ShortfallBytes == 30 * G,
        "Disco C: no cuenta dos veces carpetas anidadas y calcula la meta del 40 %");
    var text = SystemDiskAnalyzer.Report(advice);
    Assert(text.Contains("Informe del disco C") && text.Contains("== QUÉ MOVER A D · ") && text.Contains("Juegos y lanzador: Steam") &&
        text.Contains("Cómo: ") && text.Contains("== NO TOCAR · ") && text.Contains("== ARCHIVOS MÁS GRANDES") && text.Contains(F("hiberfil.sys")) &&
        text.Contains("\r\n"), "Disco C: informe TXT con todas las secciones, rutas y pasos");
    sizes[F("Program Files (x86)", "Microsoft")] = new(F("Program Files (x86)", "Microsoft"), 6 * G, 1);
    sizes[F("Program Files", "Microsoft Office")] = new(F("Program Files", "Microsoft Office"), 3 * G, 1);
    var corrected = SystemDiskAnalyzer.Build(fakeMeasure, layout, 100 * G, 10 * G, DateTimeOffset.Now).Recommendations;
    Assert(corrected.Single(r => r.Title == "Programa: Microsoft").Action == SystemDiskAnalyzer.Keep &&
        corrected.Single(r => r.Title == "Programa: Microsoft Office").Action == SystemDiskAnalyzer.Review,
        "Disco C: Edge/WebView y Office no se recomiendan para mover");
    Assert(SystemDiskAnalyzer.GoalShortfall(100, 1000) == 300 && SystemDiskAnalyzer.GoalShortfall(500, 1000) == 0 &&
        SystemDiskAnalyzer.GoalShortfall(0, 0) == 0, "Disco C: espacio que falta para la meta");
}
var nativeWatch = System.Diagnostics.Stopwatch.StartNew();
var native = await Task.Run(() => NativeHardware.Read(CancellationToken.None)).WaitAsync(TimeSpan.FromSeconds(15));
Assert(native.Contains("PROCESADOR") && native.Contains("MEMORIA") && native.Contains("UNIDADES") && native.Contains("WINDOWS"),
    "Diagnóstico nativo incluye componentes esenciales");
Assert(native.Contains("RAM instalada:") && native.Contains("RAM física utilizable:") && native.Contains("Procesadores lógicos activos:"),
    "API nativa de memoria y procesador responde");
Console.WriteLine("Diagnóstico nativo: " + nativeWatch.ElapsedMilliseconds + " ms");
Assert(ComputerHealth.LoadTile("CPU", null, "").State == ComputerHealth.Unknown && ComputerHealth.LoadTile("CPU", double.NaN,
    "").State == ComputerHealth.Unknown, "Diagnóstico sin datos no es saludable");
Assert(ComputerHealth.LoadTile("CPU", 95, "").State == ComputerHealth.High && ComputerHealth.LoadTile("RAM", 40,
    "").State == ComputerHealth.Normal, "Distinguir carga alta de avería");
Assert(ComputerHealth.SpaceState(0, 0) == ComputerHealth.Unknown && ComputerHealth.SpaceState(2L * 1073741824,
    100L * 1073741824) == ComputerHealth.Critical, "Estado de capacidad distingue falta de datos y alerta");
Assert(HardwareLimits.BootFlags("numproc 4\ntruncatememory 0x10000000\ndescription Windows").Length == 2, "Detectar límites BCD sin editar");
Assert(HardwareLimits.BootFlags("onecpu No\nremovememory 0\nusefirmwarepcisettings Yes").Length == 0, "No confundir indicadores inactivos con límites");
var restrictionRead = await Task.Run(() => HardwareLimits.Capture(CancellationToken.None)).WaitAsync(TimeSpan.FromSeconds(60));
Assert(restrictionRead.Findings.Length >= 12 && restrictionRead.Findings.Any(f => f.Name == "RAM reconocida"),
    "Diagnóstico de restricciones de solo lectura devuelve categorías aun si proveedores no responden");
Assert(HardwareLimits.Memory(16UL * 1048576, 8UL * 1048576).State == HardwareLimits.Possible, "RAM reservada requiere revisión, no diagnóstico de avería");
Assert(HardwareLimits.Memory(null, 8UL * 1048576).State == HardwareLimits.Unknown, "RAM sin datos no se presume libre de límites");
Assert(HardwareLimits.MemorySpeed("Intel(R) Core(TM) i7-9750H CPU", 3200, 2667).State == HardwareLimits.Info,
    "DDR4-2666 oficial: evitar falsa alerta de frecuencia");
Assert(HardwareLimits.MemorySpeed("Intel(R) Core(TM) i7-9750H CPU", 3200, 2133).State == HardwareLimits.Possible,
    "Frecuencia inferior a referencia requiere revisión");
Assert(PowerLimitReview.CanApplyBoost(new PowerLimitReading(Guid.NewGuid(), 100, 100, 0, 0, 0, 0)) &&
!PowerLimitReview.CanApplyBoost(new PowerLimitReading(Guid.NewGuid(), 80, 100, 0, 0, 0, 0)) &&
    !PowerLimitReview.CanApplyBoost(new PowerLimitReading(Guid.NewGuid(), 100, 100, 0, 0, 1, 0)), "Turbo solo si deshabilitado y máximo AC al 100%");
Assert(HardwareLimits.BoostMode("CPU", 0, true).State == HardwareLimits.Configured && HardwareLimits.BoostMode("CPU", null,
    true).State == HardwareLimits.Unknown, "Modo Turbo deshabilitado y datos desconocidos");
OptimizationTests.Run((ok, message) => Assert(ok, message));
var accumulator = new MetricAccumulator("C:");
accumulator.Add(100, 1);
accumulator.Add(null, 1);
accumulator.Add(10, 1);
var acc = accumulator.Read();
Assert(acc.Valid == 2 && acc.Missing == 1 && acc.Mean == 55 && acc.P95 == 100 && acc.LongestHighSeconds == 1,
    "Estadísticas de sesión conservan picos y faltantes");
var sustained = new MetricAccumulator("C:");
var independent = new MetricAccumulator("C:");
for (int sample = 0; sample < 35; sample++) { sustained.Add(99, 1, true); independent.Add(99, 1); }
Assert(ContinuousMonitor.Assessment(sustained.Read()).Contains("/ revisar") &&
    !ContinuousMonitor.Assessment(independent.Read()).Contains("/ revisar"), "Saturación requiere actividad y latencia simultáneas");
var gpuFixture = GpuEngineProbe.Aggregate([("pid_1_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_3D", 20),
("pid_2_luid_0x00000000_0x00000001_phys_0_eng_0_engtype_3D", 30), ("pid_3_luid_0x00000000_0x00000001_phys_0_eng_1_engtype_Copy", 10),
("pid_4_luid_0x00000000_0x00000002_phys_0_eng_0_engtype_3D", 75)], new Dictionary<string, uint> { { "luid_0x00000000_0x00000001", 0x8086 },
    { "luid_0x00000000_0x00000002", 0x10de } });
Assert(gpuFixture.Intel == 50 && gpuFixture.Nvidia == 75, "GPU por LUID y motor más activo; no sumar motores distintos");

var monitorFolder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-monitor-" + Guid.NewGuid().ToString("N"));
try
{
    var monitorDb = new LocalDatabase(Path.Combine(monitorFolder, "test.db"));
    var continuousTest = new ContinuousMonitor(monitorDb);
    continuousTest.Start(1, null);
    try
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while ((continuousTest.Current()?.Samples ?? 0) < 2 && continuousTest.IsRunning && DateTime.UtcNow < until)
            await Task.Delay(100);
        Assert(continuousTest.Current()?.Samples >= 2, "Monitor registra muestras reales");
        continuousTest.TogglePause();
        await Task.Delay(1200);
        long pausedCount = continuousTest.Current()!.Samples;
        await Task.Delay(1300);
        Assert(continuousTest.IsPaused && continuousTest.Current()?.Samples == pausedCount, "Pausa no añade muestras");
        continuousTest.TogglePause();
        until = DateTime.UtcNow.AddSeconds(15);
        while ((continuousTest.Current()?.Samples ?? 0) <= pausedCount && continuousTest.IsRunning && DateTime.UtcNow < until)
            await Task.Delay(100);
        Assert(continuousTest.Current()?.Samples > pausedCount, "Reanudar conserva la sesión y agrega muestras");
    }
    finally { await continuousTest.StopAsync().WaitAsync(TimeSpan.FromSeconds(15)); }
    Assert(!continuousTest.IsRunning && continuousTest.Current()?.State == "Finalizado" && ContinuousMonitor.History(monitorDb).Length == 1,
        "Finalizar guarda sesión aislada e historial");
}
finally { if (Directory.Exists(monitorFolder)) Directory.Delete(monitorFolder, true); }
var metric = new MetricSeries("C:", [10, null, 100]);
Assert(metric.Peak == 100 && metric.Average == 55 && new MetricSeries("D:", [null]).Average is null, "Picos y huecos no se convierten en cero");
Assert(HardwareLimits.Maximum("CPU", 80, true).State == HardwareLimits.Configured && HardwareLimits.Maximum("CPU", 100,
    true).State == HardwareLimits.Clear, "Máximo configurado de CPU");
Assert(!PowerLimitReview.CanApply(new PowerLimitReading(Guid.Empty, 80, 80, 0, 0)) && !PowerLimitReview.IsRestricted(null) &&
    !PowerLimitReview.IsRestricted(100), "No ofrecer cambios sin plan válido o límite");
Assert(DiagnosticProviders.Parse("advertencia") is null && DiagnosticProviders.Parse("CMPC:invalid") is null,
    "Salida ajena o inválida no invalida otros proveedores");
var parsedProvider = DiagnosticProviders.Parse("CMPC:{\"Name\":\"test\",\"Ok\":true,\"Rows\":[],\"Error\":null}");
Assert(parsedProvider is { Ok: true, Rows.Length: 0 }, "Resultado individual JSON válido aunque no tenga filas");
var partialProbe = await DiagnosticProviders.Batch(["quick", "missing"],
    "Check 'quick' { [pscustomobject]@{Value=42} }; Start-Sleep -Seconds 15", CancellationToken.None, 7);
Assert(partialProbe[0].Ok && partialProbe[0].Rows.Length == 1 && !partialProbe[1].Ok, "Conservar resultados previos al vencer plazo del proveedor");
var general = await Task.Run(() => ComputerHealth.Capture(CancellationToken.None)).WaitAsync(TimeSpan.FromSeconds(100));
Assert(general.Tiles.Length >= 8 && general.Limits is not null && general.Limits.Findings.Length >= 12,
    "Diagnóstico general completo tolera consultas parciales");
Assert(ModuleCatalog.All.Select(x => x.Id).SequenceEqual(Enumerable.Range(1, 24)), "24 módulos consecutivos");
Assert(AuditService.Classify(".MP4").Category == "Videos", "Clasificación de video");
Assert(!AuditService.Classify(".exe").Assessment.StartsWith("Revisar posible traslado"), "Ejecutable fuera del migrador");
Assert(ProgramService.InterpretList("Código: -1978335212\nNo packages found", "Git.Git") == ProgramService.Presence.Missing, "Ausencia explícita WinGet");
Assert(ProgramService.InterpretList("Código: 0\nGit Git.Git 2.50 winget", "Git.Git") == ProgramService.Presence.Installed, "Coincidencia exacta instalada");
Assert(ProgramService.InterpretList("Código: 1\nError", "Git.Git") == ProgramService.Presence.Unknown, "Error no equivale a ausencia");
var packageFixture =
    "Código: 0\n" +
    "Name     Id       Version    Available   Source\n" +
    "--------------------------------------------------\n" +
    "Git      Git.Git  2.50       2.51        winget\n" +
    "Bad      Git.G…   1.0        2.0         winget";
Assert(PackageCenter.Parse(packageFixture, "winget").Length == 1 && PackageCenter.Parse(packageFixture, "winget")[0].Id == "Git.Git",
    "Inventario descarta IDs truncados");
Assert(PackageCenter.Parse("Código: 1\n" + packageFixture, "winget").Length == 0, "Inventario fallido no genera acciones");
Assert(PackageCenter.ActionFor(unchecked((int)0x800704C7)) == PackageCenter.FailureAction.Ask, "Cancelación solicita autorización para continuar");
Assert(PackageCenter.ActionFor(unchecked((int)0x8A150105)) == PackageCenter.FailureAction.Stop, "Disco lleno detiene cola");
Assert(PackageCenter.ActionFor(unchecked((int)0x8A150109)) == PackageCenter.FailureAction.Stop, "Reinicio detiene cola");
Assert(PackageCenter.ActionFor(unchecked((int)0x8A150113)) == PackageCenter.FailureAction.Continue, "Paquete incompatible se puede omitir");
var seven = ProgramService.Catalog.Single(p => p.Id == "7zip.7zip");
Assert(PackageCenter.SupportsSilent(seven) && PackageCenter.Arguments(seven, false, @"D:\Programas\7zip.7zip", true).Contains("--silent") &&
    !PackageCenter.Arguments(seven, false, null, true).Contains("--accept-package-agreements"), "Modo silencioso no acepta licencias");
var storeEntry = ProgramService.Catalog.Single(p => p.Name == "WhatsApp");
Assert(PackageCenter.Arguments(storeEntry, false, null).Contains("msstore") && !PackageCenter.Arguments(storeEntry, false,
null).Contains("--location") && PackageCenter.Arguments(storeEntry, false, null).Contains("--no-upgrade"),
    "Store respeta volumen y no actualiza al instalar");
Assert(PackageCenter.Arguments(storeEntry, true, null)[0] == "upgrade" && !PackageCenter.Arguments(storeEntry, true,
    null).Contains("--no-upgrade") && !PackageCenter.Arguments(storeEntry, true, null).Contains("--all"), "Actualizar solo ID exacto");
Reject(() => PackageCenter.Key("otro", "Git.Git"), "Origen externo no autorizado");
Assert(ProgramService.Catalog.Where(p => p.Id is not null).Select(p => PackageCenter.Key(p.Source,
    p.Id!)).Distinct().Count() == ProgramService.Catalog.Count(p => p.Id is not null), "Catálogo sin IDs duplicados por fuente");
Assert(ProgramService.ValidateId("Git.Git") == "Git.Git", "ID válido");
Reject(() => ProgramService.ValidateId("--override"), "ID no permite opciones");
Assert(RuleStore.Under(@"C:\Users\Test\Documents\a.pdf", @"C:\Users\Test\Documents"), "Subcarpeta reconocida");
Assert(!RuleStore.Under(@"C:\Users\Test\Documents2\a.pdf", @"C:\Users\Test\Documents"), "Prefijo similar no es subcarpeta");
var rule = new PersonalRule(Guid.NewGuid(), @"C:\Users\Test\Documents", ".pdf", 1, 1, true);
var item = new AuditItem(@"C:\Users\Test\Documents\a.pdf", 2 * 1048576, "Documentos", "Revisar posible traslado; no verificado", DateTime.Now.AddDays(-2));
var policy = new RuleSettings(3, [rule], []);
Assert(RuleStore.Match(item, policy) == rule, "Regla coincide con extensión, tamaño y edad");
Assert(RuleStore.Match(item, policy with { Exceptions = [new PersonalException(Guid.NewGuid(), rule.Folder, true, true)] }) is null, "Excepción prevalece");
Reject(SafetyGate.RequireRetirement, "Retiro bloqueado al iniciar");
SafetyGate.Confirmed(() => { SafetyGate.RequireRetirement(); return true; });
Reject(SafetyGate.RequireRetirement, "El permiso de un retiro confirmado termina con esa acción");
MoveTests.Run(Assert);
Assert(GuardianEngine.SpaceLevel(9.9, 30) == "CRÍTICO" && GuardianEngine.SpaceLevel(10, 30) == "ALERTA" && GuardianEngine.SpaceLevel(20,
    30) == "PRECAUCIÓN" && GuardianEngine.SpaceLevel(30, 30) == "NORMAL" && GuardianEngine.SpaceLevel(40, 30) == "ÓPTIMO", "Umbrales exactos");
Assert(GuardianEngine.SpaceLevel(45, 50) == "PRECAUCIÓN" && GuardianEngine.SpaceLevel(50, 50) == "ÓPTIMO", "Umbral personalizado coherente");
Assert(GuardianEngine.AdaptiveSpaceLevel(40L * 1073741824, 100L * 1073741824) == "ÓPTIMO" && GuardianEngine.AdaptiveSpaceLevel(25L * 1073741824,
100L * 1073741824) == "PRECAUCIÓN" && GuardianEngine.AdaptiveSpaceLevel(9L * 1073741824, 100L * 1073741824) == "CRÍTICO",
    "Reserva del sistema adaptativa 40%");
var locationFixture = new GuardianApp("fixture", "Ejemplo", "1", @"C:\Apps\Ejemplo");
Assert(ProgramLocations.Describe(locationFixture, @"C:\", @"D:\").Status == "Revisar C", "Unidad del sistema no es destino de programas");
Assert(ProgramLocations.Describe(locationFixture with { Location = @"D:\Apps\Ejemplo" }, @"C:\", @"D:\").Status == "En unidad preferida",
    "Unidad secundaria reconocida");
Assert(ProgramLocations.Describe(locationFixture with { Location = "", ExecutableHint = "" }, @"C:\", @"D:\").Status == "Sin verificar", "No inventar rutas");
Assert(ProgramLocations.Describe(locationFixture with { ExecutableHint = @"D:\Ejemplo.exe,0" }, @"C:\", @"D:\").Status == "Ubicación mixta",
    "Indicios contradictorios no confirman traslado");
var diskNow = new GuardianDisk(DateTimeOffset.Now, @"C:\", "123", 20L * 1073741824, 100L * 1073741824);
Assert(SystemStorageReview.Growth([diskNow with { Date = diskNow.Date.AddMinutes(-5), FreeBytes = 23L * 1073741824 }],
    diskNow) == 3L * 1073741824, "Pérdida rápida de espacio");
Assert(SystemStorageReview.Growth([diskNow with { Date = diskNow.Date.AddHours(-1), FreeBytes = 90L * 1073741824 }], diskNow) == 0,
    "No atribuir crecimiento antiguo a ventana reciente");
var growthItem = new FolderGrowthItem(@"C:\Apps\Ejemplo\Datos", 200, 1, 0, false, "");
var growthBefore = new FolderGrowthSnapshot(DateTimeOffset.Now.AddMinutes(-5), "vol-a", @"C:\Apps\Ejemplo", [growthItem with { Bytes = 100 }], false);
var growthAfter = growthBefore with { Date = DateTimeOffset.Now, Items = [growthItem] };
Assert(FolderGrowthReview.Difference(growthAfter, growthItem, growthBefore) == 100, "Comparación de rutas completas");
Assert(FolderGrowthReview.Difference(growthAfter, growthItem, growthBefore with { Volume = "vol-b" }) is null, "No comparar volúmenes distintos");
Assert(FolderGrowthReview.Difference(growthAfter, growthItem with { Partial = true }, growthBefore) is null, "No comparar fila parcial");
Assert(FolderGrowthReview.Difference(growthAfter with { Partial = true }, growthItem, growthBefore) is null, "No comparar lista parcial");
Assert(FolderGrowthReview.Association(growthItem.Path, [locationFixture]).Contains("Ejemplo"), "Indicio por ubicación registrada");
Assert(FolderGrowthReview.Association(@"C:\Apps\EjemploOtro", [locationFixture]) == "Sin asociación registral", "No atribuir por prefijo de nombre");
Assert(ApplicationDestinations.Catalog.Select(x => x.Id).Distinct().Count() == ApplicationDestinations.Catalog.Length, "Guías sin identidades duplicadas");
Assert(ApplicationDestinations.Catalog.Where(x => x.Tool.Length > 0).Select(x => x.Tool).Order().SequenceEqual(new[] { "npm", "nuget-http",
    "pip", "uv" }), "Solo cachés compatibles admiten modificación en guías");
Assert(CacheService.Tools.Length == 5 && CacheService.Tools.Select(CacheService.Variable).Distinct().Count() == 5, "Lista cerrada de variables de usuario");
var childTemp = new System.Diagnostics.ProcessStartInfo("winget.exe") { UseShellExecute = false };
var previousTemp = Environment.GetEnvironmentVariable("TEMP", EnvironmentVariableTarget.Process);
InstallerTemporary.SetChildEnvironment(childTemp, @"D:\ConfigMiPC-Temp-test");
Assert(childTemp.Environment["TEMP"] == @"D:\ConfigMiPC-Temp-test" && childTemp.Environment["TMP"] == @"D:\ConfigMiPC-Temp-test",
    "Redirección limitada al proceso hijo");
Assert(Environment.GetEnvironmentVariable("TEMP", EnvironmentVariableTarget.Process) == previousTemp, "No altera entorno del proceso actual");
Assert(InstallerTemporary.Apply(childTemp, false, "winget") is null && InstallerTemporary.Apply(childTemp, true, "msstore") is null,
    "Sin autorización o Microsoft Store no redirige");
Reject(() => InstallerTemporary.SetChildEnvironment(childTemp, "relative"), "Rechazar ruta temporal relativa");
Assert(!CacheService.SupportedVariable("TEMP") && !CacheService.SupportedVariable("TMP") && !CacheService.SupportedVariable("NUGET_PACKAGES"),
    "No modificar temporales globales ni paquetes");
Assert(CacheService.SupportedVariable("NUGET_SCRATCH") && CacheService.Relative("nuget-scratch") == @"Temporales\NuGet", "Temporal específico y reversible");
Assert(ApplicationDestinations.Catalog.Where(g => g.Tool.Length > 0).All(g => g.Relative == CacheService.Relative(g.Tool)),
    "Guías coinciden con configuración de cachés");
var anomalyDate = DateTimeOffset.Now;
var anomalyBefore = new StorageBaseline(anomalyDate.AddMinutes(-5), "vol-a", @"C:\Datos", [new StorageEntry(@"C:\Datos\anterior", true, false, false)], true);
var anomalyAfter = anomalyBefore with { Date = anomalyDate, Entries = [new StorageEntry(@"C:\Datos\anterior", true, true, false),
    new StorageEntry(@"C:\Datos\nueva", true, false, false)] };
Assert(StorageAnomalies.Compare(anomalyAfter, anomalyBefore).Length == 2, "Cambio oculto y carpeta nueva");
Assert(StorageAnomalies.Compare(anomalyAfter, null).Length == 0, "Primera referencia no genera anomalías");
Assert(StorageAnomalies.Compare(anomalyAfter with { Complete = false }, anomalyBefore).Length == 0, "Lectura incompleta no genera hallazgos");
Assert(StorageAnomalies.Compare(anomalyAfter, anomalyBefore with { Volume = "vol-b" }).Length == 0, "No comparar identidad distinta");
Assert(StorageAnomalies.Compare(anomalyAfter, anomalyBefore with { Date = anomalyDate.AddDays(-8) }).Length == 0, "No comparar referencia demasiado antigua");
Assert(StorageAnomalies.Compare(anomalyAfter with { Entries = anomalyBefore.Entries }, anomalyBefore).Length == 0, "Sin cambios no hay hallazgos");
Assert(DestinationVerification.Ids.Length == 11 && DestinationVerification.Ids.Distinct().Count() == 11, "Seis carpetas y cinco variables");
Assert(DestinationVerification.Evaluate("cache:pip", "pip", @"D:\Cache\PIP", @"C:\cache", "a", "a", true).Alert, "Destino autorizado cambió");
Assert(!DestinationVerification.Evaluate("cache:pip", "pip", @"D:\Cache\PIP", @"C:\cache", null, "a", true).Alert, "No presumir referencia");
Assert(!DestinationVerification.Evaluate("cache:pip", "pip", @"D:\Cache\PIP", @"C:\cache", "a", "b", true).Alert, "Volumen diferente exige revisión");
Assert(DestinationVerification.Evaluate("cache:pip", "pip", @"D:\Cache\PIP", @"D:\Cache\PIP", "a", "a", true).Status == "Configuración coincide",
    "Configuración válida sin inferir uso");
Assert(DestinationVerification.Evaluate("cache:pip", "pip", @"D:\Cache\PIP", @"D:\Cache\PIP", "a", "a", false).Alert, "Carpeta no validada");
var destinationFixture = new VolumeInfo(@"D:\", "Datos", "NTFS", "123", 100L * 1073741824, 90L * 1073741824, false);
Assert(ApplicationDestinations.Destination(ApplicationDestinations.Find("ea"), destinationFixture) == @"D:\Juegos\EA Games",
    "Destino EA relativo al volumen preferido");
Assert(ApplicationDestinations.Catalog.All(g => !System.IO.Path.IsPathRooted(g.Relative) && !g.Relative.Contains("..") &&
    g.Source.StartsWith("https://")), "Rutas relativas y ayuda oficial HTTPS");
Assert(ProgramService.ProposedFolder("Git.Git") is null, "Instalador usa destino nativo, no D");
Assert(GuardianEvents.ProposedFolder(null) is null, "Sin destino no se propone traslado");
var queue = new GuardianEvents();
for (int i = 0; i < 2100; i++) queue.Signal("test-" + i);
Assert(queue.Count <= 2048 && queue.TakeOverflow(), "Cola de eventos acotada");
var savedQueue = queue.Snapshot();
queue.Clear();
Assert(queue.Count == 0, "Pausa limpia cola de eventos");
queue.Restore(savedQueue, DateTimeOffset.UtcNow);
Assert(queue.Count == 2048, "Recuperación de cola");
queue.Restore([new("expired", DateTimeOffset.UtcNow.AddDays(-2))], DateTimeOffset.UtcNow);
Assert(queue.Count == 0, "Descartar eventos caducados");
Assert(ProgramService.MaintenanceArguments("upgrade", "Git.Git").SequenceEqual(new[] { "upgrade", "--id", "Git.Git", "--exact", "--source",
    "winget", "--interactive" }), "Actualización exacta interactiva");
Reject(() => ProgramService.MaintenanceArguments("uninstall", "--all"), "No admite desinstalación masiva por ID");
Reject(() => ProgramService.MaintenanceArguments("install", "Git.Git"), "Operación de mantenimiento restringida");
Assert(BackupService.PersonalFolders.All(n => SetupService.Folders.Contains(n)), "Carpetas de respaldo secundario incluidas en estructura");
Assert(PortableUpdater.ReadManifest(new string('a', 64) + "  ConfigMiPC.exe") == new string('a', 64), "Manifiesto portable válido");
Reject(() => PortableUpdater.ReadManifest(new string('a', 64) + "  otro.exe"), "Manifiesto de otro ejecutable rechazado");
Assert(UpdateService.ValidTag("build-" + new string('a', 40)), "Etiqueta exacta de publicación");
Assert(!UpdateService.ValidTag("build-../test") && !UpdateService.ValidDigest("sha256:bad"), "Rechazar referencias de actualización inválidas");
Assert(DownloadService.Routes.Length == 6 && DownloadService.Routes.Select(r => r.Id).Distinct().Count() == 6, "Seis carpetas conocidas independientes");
Reject(() => DownloadService.Route("AppData"), "No admite redirigir AppData");
Assert(DownloadService.Routes.All(r => SetupService.Folders.Contains(r.DestinationName)), "Destinos de carpetas incluidos en estructura");
Assert(SetupService.Folders.Distinct().Count() == SetupService.Folders.Length, "Carpetas iniciales sin duplicados");
Assert(GamingPreferences.Canonical("FC26Trial") == "FC26" && GamingPreferences.Canonical("PokeMMO") == "PokeMMO",
    "Perfiles Gaming independientes y Trial compatible");
Reject(() => GamingPreferences.Canonical("otro"), "Juego desconocido rechazado");
Assert(GamingReview.Recommend(90, 90, 85).Length == 4, "Recomendaciones por CPU, RAM y disco");
Assert(GamingReview.Recommend(null, 30, 20).Any(x => x.Contains("incompleta")), "Medición desconocida no se interpreta como libre");
Assert(GuardianTelemetry.Cpu(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(10), 4) == 0.25, "CPU propia normalizada por procesadores lógicos");
Assert(GuardianTelemetry.Cpu(TimeSpan.Zero, TimeSpan.Zero, 4) is null, "Intervalo inválido sin muestra");
Assert(GamingPreferences.NormalizeSuggestions(new[] { "brave", "BRAVE", "Telegram", "explorer", "obs64" }).Length == 2,
    "Sugerencias Gaming limitadas y sin duplicados");
Assert(GamingApplications.SameProcess(new("brave", 123, 456, 10), new("BRAVE", 123, 456, 20)) && !GamingApplications.SameProcess(new("brave",
    123, 456, 10), new("brave", 123, 789, 10)), "Identidad de proceso independiente de RAM y resistente a reutilización PID");
var sampleTime = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
var habits = GuardianHabits.Observe([], sampleTime, false, 20, 40, 10);
Assert(GuardianHabits.Observe(habits, sampleTime.AddMinutes(5), false, 20, 40, 10).Length == 1, "Hábitos sin duplicar intervalo");
Assert(GuardianHabits.Observe(habits, sampleTime.AddMinutes(30), true, null, null, null)[0].LowLoad == false,
    "Gaming no se considera horario de mantenimiento");
Assert(
    StartupImpact.Parse(
        "<Events><Event><System><EventID>100</EventID></System><EventData><Data Name='BootTime'>12345</Data></EventData></Event></Events>")
        .Single().Milliseconds == 12345,
    "Tiempo de arranque histórico");
Assert(ResidueReport.Describe([new("Carpeta", @"C:\\App", "prueba", 1048576), new("Carpeta", @"C:\\App\\Cache", "prueba",
    1048576)]).Contains("1 carpetas medidas"), "Residuos anidados no duplicados");
Assert(GameCompatibility.MemoryResult(8UL * 1048576) == "Alcanza RAM mínima" &&
GameCompatibility.MemoryResult(12UL * 1048576) == "Alcanza RAM recomendada" && GameCompatibility.MemoryResult(null) == "No verificado",
    "Compatibilidad RAM sin adivinar datos ausentes");
using (var self = System.Diagnostics.Process.GetCurrentProcess())
{
    var identity = new GameIdentity(self.ProcessName, self.Id, self.StartTime.ToUniversalTime().Ticks);
    Assert(GamingSession.Probe(identity) == GamingSession.IdentityStatus.Active, "Identidad exacta de proceso activo");
    Assert(GamingSession.Probe(identity with
    {
        Started = identity.Started - 1
    }) == GamingSession.IdentityStatus.Ended, "PID reutilizado no equivale a sesión original");
}
var optionalAlert = new GuardianAlert(DateTimeOffset.Now, "Archivo", "Revisar", @"C:\\Users\\Test\\file.mp4", @"D:\\Videos", 123);
var denied = new OptimizationRating("Recomendación", RecommendationPolicy.Key(optionalAlert), "No útil", DateTimeOffset.Now);
Assert(RecommendationPolicy.Dismissed(optionalAlert, [denied]) && !RecommendationPolicy.Dismissed(optionalAlert with { Bytes = 456 }, [denied]),
    "Aprendizaje conserva rechazo solo para evidencia equivalente");
var modifiedAlert = optionalAlert with { ModifiedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
var sameEvidence = modifiedAlert with { Message = "Otro origen de detección" };
Assert(RecommendationPolicy.Equivalent(modifiedAlert, sameEvidence), "Detecciones de archivo equivalentes no se duplican por origen");
Assert(!RecommendationPolicy.Equivalent(modifiedAlert, modifiedAlert with { ModifiedUtc = modifiedAlert.ModifiedUtc!.Value.AddSeconds(1) }),
    "Cambio de fecha de modificación permite reevaluación");
Assert(!RecommendationPolicy.Equivalent(modifiedAlert, modifiedAlert with { Destination = @"D:\\Otros" }), "Cambio de destino permite reevaluación");
var correctedHabit = GuardianHabits.Observe(habits, sampleTime.AddMinutes(5), true, null, null, null);
Assert(correctedHabit.Length == 1 && correctedHabit[0].LowLoad == false, "Carga posterior invalida observación optimista del mismo intervalo");
Assert(GuardianHabits.Observe(correctedHabit, sampleTime.AddMinutes(10), false, 20, 40, 10)[0].LowLoad == false, "No ocultar actividad intensa del intervalo");
var criticalAlert = optionalAlert with { Kind = "Almacenamiento" };
Assert(!RecommendationPolicy.Dismissed(criticalAlert, [denied with { Subject = RecommendationPolicy.Key(criticalAlert) }]),
    "No se ocultan avisos de almacenamiento");
Assert(ResidueRecovery.EligibleName("cache.TMP") && !ResidueRecovery.EligibleName("document.docx") &&
    !ResidueRecovery.EligibleName("settings.json"), "Retiro recuperable limitado a temporales");
Assert(!new GamingPreference("FC26", false, false, true).AdaptiveReview, "Muestreo automático Gaming desactivado de fábrica");
Assert(NavigationLayout.Areas.Length == 5 && NavigationLayout.Areas.SelectMany(x => x.Routes).Select(x =>
    x.Module).Distinct().Order().SequenceEqual(Enumerable.Range(1, 24)), "Cinco áreas conservan acceso a los 24 módulos");
Assert(NavigationLayout.Areas.Select(x => x.Label).SequenceEqual(["Inicio", "Espacio", "Programas", "Juegos", "Ajustes"]) &&
    NavigationLayout.AreaFor(4, "analysis").Label == "Espacio" && NavigationLayout.AreaFor(4).Label == "Espacio" &&
    NavigationLayout.AreaFor(15).Label == "Inicio", "Menú sencillo: espacio reunido y rendimiento dentro de los detalles de Inicio");
HomeSummaryTests.Run(Assert);
OneClickTests.Run(Assert);
Assert(NavigationLayout.Areas.SelectMany(x => x.Routes).Select(x => (x.Module, x.Section)).Distinct().Count() == NavigationLayout.Areas.Sum(x =>
    x.Routes.Length), "Rutas de navegación no duplicadas");
Assert(ResidueRecovery.CanReviewRestore("Copia verificada; retiro pendiente") &&
    !ResidueRecovery.CanReviewRestore("Copia pendiente; origen conservado"), "Recuperación de interrupciones exige copia verificada y revalidación");
var wizardCatalog = WizardProgress.CatalogKey(["a", "b"]);
Assert(WizardProgress.Resume(new(wizardCatalog, 2), wizardCatalog, 3) == 2, "Asistente recupera grupo guardado");
Assert(WizardProgress.Resume(new(wizardCatalog, 2), WizardProgress.CatalogKey(["b", "a"]), 3) == 0, "Catálogo cambiado reinicia posición sin borrar selección");
Assert(WizardProgress.Resume(new(wizardCatalog, 9), wizardCatalog, 3) == 3, "Grupo guardado limitado al tamaño del catálogo");
Assert(ResidueRecovery.EligibleName("old.temp") && !ResidueRecovery.EligibleName("old.log"), "Solo extensiones temporales acotadas");
var baselineFile = new ReviewFile(@"C:\\App\\old.tmp", 100, DateTime.UtcNow, "identity", "volume", new string('A', 64));
Assert(ResidueRecovery.MatchesBefore(baselineFile, [baselineFile]) && !ResidueRecovery.MatchesBefore(baselineFile with { Hash = new string('B',
    64) }, [baselineFile]) && !ResidueRecovery.MatchesBefore(baselineFile, null), "Exigir evidencia individual íntegra anterior");
Assert(ResidueRecovery.AllowedFolder(@"C:\App\Temp", @"C:\App") && !ResidueRecovery.AllowedFolder(@"C:\App\Data", @"C:\App"), "Solo subcarpeta Temp directa");
var beforePerf = new PerformanceReading(DateTimeOffset.Now.AddMinutes(-2), 80, 60, 20, [], []);
var afterPerf = beforePerf with { Date = beforePerf.Date.AddMinutes(1), Cpu = 70 };
var outcome = OptimizationOutcome.Evaluate("Cerrar aplicaciones secundarias", "CPU", beforePerf, afterPerf, true);
Assert(outcome.Change == -10 && outcome.Verdict == "Carga menor observada", "Resultado medido sin afirmar causalidad");
Reject(() => OptimizationOutcome.Evaluate("Cerrar aplicaciones secundarias", "CPU", beforePerf, afterPerf, false), "Comparación no equivalente rechazada");
Reject(() => OptimizationOutcome.Evaluate("Cerrar aplicaciones secundarias", "CPU", beforePerf, afterPerf with { Cpu = null }, true),
    "Medición desconocida rechazada");
Assert(OptimizationOutcome.Valid(outcome, DateTimeOffset.Now) && !OptimizationOutcome.Valid(outcome with { Change = 101 }, DateTimeOffset.Now),
    "Resultados aprendidos validables antes de importar");
var modes = GuardianTelemetry.Add([], "Gaming", TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(10), 4, 25 * 1048576);
modes = GuardianTelemetry.Add(modes, "Gaming", TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(20), 4, 30 * 1048576);
Assert(modes.Length == 1 && Math.Abs(modes[0].AverageCpu!.Value - 0.5) < 0.001 && modes[0].PeakMB == 30 && modes[0].Samples == 2,
    "Consumo ponderado por tiempo y pico RAM por modo");
var sessionIdentity = new GameIdentity("FC26", 123, 456);
Assert(!new GamingAuthorization(sessionIdentity, DateTimeOffset.Now).AdaptiveReview, "Autorizaciones anteriores no habilitan medición periódica");
var manualAuth = new GamingAuthorization(sessionIdentity, DateTimeOffset.Now);
Assert(!GamingReview.SamplingAllowed(null, false) && GamingReview.SamplingAllowed(manualAuth, false) && !GamingReview.SamplingAllowed(manualAuth,
true) && GamingReview.SamplingAllowed(manualAuth with { AdaptiveReview = true }, true),
    "Muestreo periódico exige autorización específica, incluso en el servicio");
var closureApp = new GamingApplication("brave", 222, 333, 100);
var pendingClosure = new GamingClosure(Guid.NewGuid(), sessionIdentity, closureApp, DateTimeOffset.Now.AddDays(-1), "Solicitud enviada; verificar estado");
var reviewedClosure = pendingClosure with { Id = Guid.NewGuid(), Date = DateTimeOffset.Now, State = "Reapertura revisada por usuario" };
Assert(GamingClosureJournal.ReviewOrder([reviewedClosure, pendingClosure])[0] == pendingClosure,
    "Recuperaciones pendientes tienen prioridad sobre historial reciente");
var folder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-Smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var gateFolder = Path.Combine(folder, "gate");
    using (var lease = OperationGate.TryEnter(gateFolder))
    {
        Assert(lease is not null, "Bloqueo global adquirido");
        Assert(OperationGate.TryEnter(gateFolder) is null, "Operación simultánea rechazada");
    }
    using (var lease = OperationGate.TryEnter(gateFolder))
    {
        Assert(lease is not null, "Bloqueo liberado al terminar");
    }
    var priorityFolder = Path.Combine(folder, "priority");
    using (var background = OperationCoordinator.TryBeginBackground(priorityFolder))
    {
        Assert(background is not null, "Guardian obtiene turno libre");
        using (var request = OperationCoordinator.TryBeginUser(priorityFolder))
        {
            Assert(request is not null && OperationCoordinator.UserWaiting(priorityFolder), "Reserva de prioridad del usuario");
            Assert(OperationCoordinator.TryBeginBackground(priorityFolder) is null, "No inicia otra revisión de fondo");
            Assert(OperationGate.TryEnter(priorityFolder) is null, "No interrumpe operación existente");
        }
    }
    using (var request = OperationCoordinator.TryBeginUser(priorityFolder))
    using (var user = OperationCoordinator.AcquireUser(CancellationToken.None, TimeSpan.FromSeconds(1), priorityFolder).GetAwaiter().GetResult())
    {
        Assert(request is not null && user is not null, "Usuario obtiene turno reservado");
        Assert(OperationCoordinator.TryBeginBackground(priorityFolder) is null, "Guardian respeta turno de usuario");
    }
    using (var resumed = OperationCoordinator.TryBeginBackground(priorityFolder))
    {
        Assert(resumed is not null, "Guardian reanuda tras liberar turno");
    }
    using (var blocked = OperationCoordinator.TryBeginBackground(priorityFolder))
    using (var request = OperationCoordinator.TryBeginUser(priorityFolder))
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        bool wasCancelled = false;
        try
        {
            using var unexpected = OperationCoordinator.AcquireUser(cancelled.Token, TimeSpan.FromSeconds(1), priorityFolder).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { wasCancelled = true; }
        Assert(wasCancelled && blocked is not null && request is not null, "Cancelar espera no interrumpe el titular del bloqueo");
        bool timedOut = false;
        try
        {
            using var unexpected = OperationCoordinator.AcquireUser(CancellationToken.None, TimeSpan.Zero, priorityFolder).GetAwaiter().GetResult();
        }
        catch (TimeoutException) { timedOut = true; }
        Assert(timedOut && OperationGate.TryEnter(priorityFolder) is null, "Espera vencida no inicia operación ni libera bloqueo ajeno");
    }
    var journalDb = new LocalDatabase(Path.Combine(folder, "journal.db"));
    var first = OperationJournal.Begin("Primera", journalDb);
    OperationJournal.Set(first.Id, "En ejecución", "Prueba", journalDb);
    var second = OperationJournal.Begin("Segunda", journalDb);
    Assert(OperationJournal.Read(journalDb).Single(x => x.Id == first.Id).State == "Revisión necesaria", "Solicitud interrumpida no se reejecuta");
    OperationJournal.Set(second.Id, "Finalizada; revisar resultado", "Prueba", journalDb);
    Assert(OperationJournal.Read(journalDb).First().State == "Finalizada; revisar resultado", "Resultado persistido");
    var residue = new ResidueCandidate("Carpeta", @"C:\\Apps\\Example", "candidato", 100);
    Assert(ResidueEvidence.Compare([residue], [residue], [new("other", "Otro", "1",
        @"C:\\Apps")]).Single().Evidence.StartsWith("Posible ubicación compartida"), "Dependencia compartida prevalece sobre evidencia anterior");
    Assert(ResidueEvidence.Compare([residue], null, []).Single().Evidence.StartsWith("Sin inventario previo"), "Sin evidencia no inferir propiedad");
    var gameIdentity = new GameIdentity("FC26", 123, 456);
    var reading = new GamingReading(gameIdentity, DateTimeOffset.Now, 90, 90, 20, "Prueba", []);
    Assert(GamingReview.PersistentPressure([reading, reading with { Date = reading.Date.AddSeconds(-10) },
        reading with { Date = reading.Date.AddSeconds(-20) }], reading).StartsWith("Presión repetida"), "Gaming distingue presión repetida");
    var legacy = Path.Combine(folder, "legacy.json");
    File.WriteAllText(legacy, "{\"Level\":3}");
    var dbpath = Path.Combine(folder, "isolated.db");
    var db = new LocalDatabase(dbpath);
    Assert(db.Read<RuleSettings>("rules", legacy)?.Level == 3, "Importación de configuración anterior");
    db.Write("rules", new RuleSettings(2, [], []));
    Assert(new LocalDatabase(dbpath).Read<RuleSettings>("rules", legacy)?.Level == 2, "Persistencia SQLite tras reabrir");
    Assert(File.Exists(legacy), "Registro anterior conservado");
    db.Write<GamingChange?>("gaming-change", null);
    Assert(db.Read<GamingChange>("gaming-change") is null, "Restauración Gaming: nulo persistido legible");
    db.WriteBatch(new Dictionary<string, string> { { "wizard-selected", "[\"winget:Git.Git\"]" }, { "gaming-preferences", "[]" } });
    Assert(db.Read<string[]>("wizard-selected")!.Length == 1 && db.Read<GamingPreference[]>("gaming-preferences")!.Length == 0,
        "Importación conjunta de preferencias");
    db.Append(DateTimeOffset.UtcNow, new HistoryItem(DateTimeOffset.Now, "Prueba", "Evento", "OK"));
    Assert(new LocalDatabase(dbpath).Events<HistoryItem>().Single().State == "OK", "Historial SQLite persistente");
    HistoryWriter.Add("Prueba escritor", "Evento", "OK", db);
    var written = new LocalDatabase(dbpath).Events<HistoryItem>().Single(x => x.Kind == "Prueba escritor");
    Assert(written.Subject == "Evento" && written.State == "OK" && written.Detail is null,
        "Historial: escritor de Core conserva el formato de evento");
    var source = Path.Combine(folder, "source.txt");
    var copy = Path.Combine(folder, "copy.txt");
    byte[] data = System.Text.Encoding.UTF8.GetBytes("ConfigMiPC test fixture");
    File.WriteAllBytes(source, data);
    using (var s = MigrationNative.OpenReadLocked(source))
    {
        Assert(CleanupService.Hash(s, CancellationToken.None) == Convert.ToHexString(SHA256.HashData(data)), "SHA-256 de archivo aislado");
        Assert(MigrationNative.Check(s.SafeFileHandle, source).Length > 0, "Identidad de archivo por handle");
        using var d = new FileStream(copy, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        s.Position = 0;
        s.CopyTo(d);
        d.Flush(true);
        Assert(CleanupService.Hash(d, CancellationToken.None) == CleanupService.Hash(s, CancellationToken.None), "Copia idéntica");
    }
    Reject(() => { using var d = new FileStream(copy, FileMode.CreateNew); }, "No sobrescribir copia");
    Assert(File.ReadAllBytes(copy).SequenceEqual(data), "Copia intacta");
    using (var s = MigrationNative.OpenReadLocked(source, true))
    {
        MigrationNative.MarkDelete(s);
    }
    Assert(!File.Exists(source) && File.Exists(copy), "Retiro por handle solo de archivo de prueba");
    Assert(MigrationNative.VolumeId(Path.GetPathRoot(copy)!).StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase), "Identidad GUID de volumen");
}
finally { Directory.Delete(folder, true); }
// The original lock filenames are a cross-process compatibility contract.
var contractLockFolder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-lock-contract-" + Guid.NewGuid().ToString("N"));
try
{
    using (var operation = OperationGate.TryEnter(contractLockFolder))
    using (var foreground = OperationCoordinator.TryBeginUser(contractLockFolder))
    {
        Assert(operation is not null && File.Exists(Path.Combine(contractLockFolder, "operation.lock")),
            "Contrato RC14: operation.lock real");
        Assert(foreground is not null && File.Exists(Path.Combine(contractLockFolder, "foreground.lock")),
            "Contrato RC14: foreground.lock real");
    }
    Assert(File.Exists(Path.Combine(contractLockFolder, "operation.lock")) &&
        File.Exists(Path.Combine(contractLockFolder, "foreground.lock")),
        "Contrato RC14: los archivos de bloqueo permanecen al liberar sus handles");
}
finally
{
    // Only remove the unique disposable test directory, never the live lock files.
    if (Directory.Exists(contractLockFolder))
        Directory.Delete(contractLockFolder, true);
}
// The migrated services must reside in the non-graphical assembly.
var coreAssembly = typeof(LocalDatabase).Assembly;
Assert(coreAssembly.GetName().Name == "ConfigMiPC.Core" && coreAssembly != typeof(ConfigMiPC.MainWindow).Assembly,
    "Arquitectura: núcleo separado de la aplicación gráfica");
Assert(new[] { typeof(OperationJournal), typeof(OperationGate), typeof(OperationCoordinator),
    typeof(SafetyGate), typeof(WizardProgress), typeof(WindowsQuery) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: los siete servicios iniciales pertenecen a Core");
var coreReferences = coreAssembly.GetReferencedAssemblies().Select(reference => reference.Name ?? "").ToArray();
Assert(!coreReferences.Any(name => name is "ConfigMiPC" or "PresentationFramework" or "PresentationCore" or "WindowsBase" or "System.Windows.Forms"
    || name.StartsWith("Wpf.Ui", StringComparison.OrdinalIgnoreCase) || name.StartsWith("WPF-UI", StringComparison.OrdinalIgnoreCase)),
    "Arquitectura: Core no referencia la interfaz ni bibliotecas gráficas");
Assert(new[] { typeof(PreferenceStore), typeof(PreferredPaths), typeof(VolumeService),
    typeof(MigrationNative), typeof(ModuleDefinition), typeof(NavigationLayout), typeof(ModuleCatalog),
    typeof(WindowsPowerPlatform), typeof(NativePowerStatus) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: plataforma, persistencia y catálogo pertenecen a Core");
Assert(ModuleCatalog.All.Select(module => module.Id).SequenceEqual(Enumerable.Range(1, 24)),
    "Arquitectura: catálogo conserva los identificadores de los 24 módulos");
Assert(NativePowerStatus.DecodeLine(0) == PowerLineState.Offline
    && NativePowerStatus.DecodeLine(1) == PowerLineState.Online
    && NativePowerStatus.DecodeLine(255) == PowerLineState.Unknown,
    "Energía nativa: estados sin corriente, con corriente y desconocido");
Assert(NativePowerStatus.DecodePercent(0) == 0f && NativePowerStatus.DecodePercent(20) == 0.20f
    && NativePowerStatus.DecodePercent(21) > 0.20f && NativePowerStatus.DecodePercent(100) == 1f,
    "Energía nativa: porcentaje y umbral de batería baja RC14");
Assert(NativePowerStatus.DecodePercent(101) == 1f && NativePowerStatus.DecodePercent(255) == 1f,
    "Energía nativa: conversión histórica WinForms sin cambios");
var nativeBattery = NativePowerStatus.BatteryLifePercent;
Assert(nativeBattery >= 0f && nativeBattery <= 1f, "Energía nativa: consulta real en Windows");
Assert(new[] { typeof(HardwareService), typeof(NativeHardware), typeof(StorageHistory),
    typeof(SecurityService), typeof(StartupService), typeof(DriverService) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: seis servicios de diagnóstico y almacenamiento pertenecen a Core");
Assert(new[] { typeof(GuardianHabits), typeof(GuardianTelemetry), typeof(OptimizationFeedback),
    typeof(StartupImpact), typeof(DiskActivityProbe), typeof(GpuEngineProbe) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: hábitos, telemetría, valoraciones y medición nativa pertenecen a Core");
Assert(new[] { typeof(StartupReview), typeof(SetupService), typeof(HistoryWriter),
    typeof(HistoryItem), typeof(ExecutableIdentity) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: configuración, historial y versión pertenecen a Core");
Assert(typeof(GuardianTray).Assembly == typeof(ConfigMiPC.MainWindow).Assembly,
    "Arquitectura: bandeja de Guardian permanece en el ejecutable");
var identityFixture = new string('a', 40);
Assert(ExecutableIdentity.CommitFromInformationalVersion("1.0.0-rc.14+" + identityFixture) == identityFixture
    && ExecutableIdentity.CommitFromInformationalVersion("1.0.0-rc.14." + identityFixture) == identityFixture,
    "Actualización: reconoce las dos formas históricas del commit");
Assert(ExecutableIdentity.CommitFromInformationalVersion(null) is null
    && ExecutableIdentity.CommitFromInformationalVersion("1.0.0-rc.14") is null
    && ExecutableIdentity.CommitFromInformationalVersion("1.0+" + identityFixture + "0") is null,
    "Actualización: rechaza versión ausente o commit de longitud incorrecta");
Assert(new[] { typeof(GuardianStore), typeof(SystemStorageReview), typeof(ProgramService),
    typeof(OptimizationRuntime), typeof(GamingSession), typeof(LocalHistory) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: seis grupos funcionales del backend pertenecen a Core");
Assert(new[] { typeof(GuardianEngine), typeof(GuardianCycleTimer), typeof(IGuardianTray),
    typeof(UpdateService), typeof(PortableUpdater) }.All(type => type.Assembly == coreAssembly),
    "Arquitectura: motor Guardian y actualizador pertenecen a Core");
var facadeTypes = new[] { typeof(ConfigMiPC.Core.Features.Inicio.InicioFacade),
    typeof(ConfigMiPC.Core.Features.Programas.ProgramasFacade), typeof(ConfigMiPC.Core.Features.Archivos.ArchivosFacade),
    typeof(ConfigMiPC.Core.Features.Rendimiento.RendimientoFacade), typeof(ConfigMiPC.Core.Features.Gaming.GamingFacade),
    typeof(ConfigMiPC.Core.Features.Ajustes.AjustesFacade), typeof(OperationRunner) };
Assert(facadeTypes.All(type => type.Assembly == coreAssembly), "Arquitectura: seis fachadas y OperationRunner en Core");
OperationRunnerTests.Run(Assert).GetAwaiter().GetResult();
GuardianTimerTests.Run(Assert);
PersistenceCompatibilityTests.Run(Assert);
Console.WriteLine("Pruebas de humo completadas.");
