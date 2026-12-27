using System.IO;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;

internal static class OneClickTests
{
    internal static void Run(Action<bool, string> assert)
    {
        GameMode(assert);
        Watcher(assert);
        Rules(assert);
        Playing(assert);
        Startup(assert);
        Watch(assert);
        Diagnose(assert);
        Match(assert);
        ReleaseBrake(assert);
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            RealStartup(assert);
            RealSpace(assert);
            Real(assert);
        }
    }
    private static void GameMode(Action<bool, string> assert)
    {
        string? game = null;
        bool blocked = false;
        (FakePower Power, GameBoost Boost, MemoryStore Store) Make()
        {
            var power = new FakePower();
            var store = new MemoryStore();
            return (power, new GameBoost(power, store, () => game, () => blocked), store);
        }
        {
            var (power, boost, _) = Make();
            game = "FC26";
            assert(boost.Tick() == GameBoostEvent.None && power.Writes == 0, "Juego: sin tu permiso no cambia nada");
            boost.SetEnabled(true);
            assert(boost.Tick() == GameBoostEvent.Started && power.Plan == PowerIds.HighPerformance && boost.Raised, "Juego: al abrirlo sube la energía");
            var writes = power.Writes;
            assert(boost.Tick() == GameBoostEvent.None && power.Writes == writes, "Juego: mientras juegas no insiste");
            game = null;
            assert(boost.Tick() == GameBoostEvent.None && power.Plan == PowerIds.HighPerformance, "Juego: un reinicio breve no cuenta como cierre");
            assert(boost.Tick() == GameBoostEvent.Ended && power.Plan == PowerIds.Balanced && boost.State() is null, "Juego: al cerrarlo vuelve la energía anterior");
        }
        {
            var (power, boost, _) = Make();
            boost.SetEnabled(true);
            power.Plans.Remove(PowerIds.HighPerformance);
            game = "FC26";
            boost.Tick();
            assert(power.Mode == PowerIds.ModeBestPerformance && power.Plan == PowerIds.Balanced, "Juego: sin plan de alto rendimiento usa el modo de energía");
            power.Ac = false;
            boost.Tick();
            assert(power.Mode == PowerIds.ModeBalanced && !boost.Raised, "Juego: al desconectar el cargador baja la energía");
            power.Ac = true;
            boost.Tick();
            assert(power.Mode == PowerIds.ModeBestPerformance, "Juego: al volver a conectarlo la sube");
            power.Mode = PowerIds.ModeBestEfficiency;
            game = null;
            boost.Tick();
            boost.Tick();
            assert(power.Mode == PowerIds.ModeBestEfficiency && boost.State() is null, "Juego: respeta un cambio hecho por ti");
        }
        {
            var (power, boost, store) = Make();
            boost.SetEnabled(true);
            game = "FC26";
            boost.Tick();
            game = null;
            var reopened = new GameBoost(power, store, () => game, () => false);
            power.DenyWrites = true;
            reopened.Tick();
            assert(reopened.Tick() == GameBoostEvent.None && reopened.Raised, "Juego: si Windows no deja restaurar, lo recuerda");
            power.DenyWrites = false;
            assert(reopened.Tick() == GameBoostEvent.Ended && power.Plan == PowerIds.Balanced, "Juego: tras un cierre inesperado termina de restaurar");
        }
        {
            var (power, boost, _) = Make();
            boost.SetEnabled(true);
            game = "FC26";
            power.Ac = false;
            assert(boost.Tick() == GameBoostEvent.Started && power.Writes == 0, "Juego: con batería no sube el consumo");
            (power, boost, _) = Make();
            boost.SetEnabled(true);
            blocked = true;
            boost.Tick();
            assert(power.Writes == 0, "Juego: no pisa otro cambio de energía pendiente");
            blocked = false;
            (power, boost, _) = Make();
            boost.SetEnabled(true);
            power.Plan = Guid.NewGuid();
            boost.Tick();
            assert(power.Writes == 0, "Juego: conserva el plan del fabricante");
            game = null;
        }
        {
            var (power, boost, _) = Make();
            game = "FC26";
            assert(boost.Check() == GameBoostCheck.CanRaise && power.Writes == 0, "Jugando: analizar solo mira la energía");
            assert(boost.RaiseNow() && boost.Enabled && power.Plan == PowerIds.HighPerformance && boost.Check() == GameBoostCheck.Ready, "Jugando: Optimizar da la energía con el juego ya abierto");
            game = null;
            boost.Tick();
            assert(boost.Tick() == GameBoostEvent.Ended && power.Plan == PowerIds.Balanced, "Jugando: al cerrar el juego vuelve la energía");
            (power, boost, _) = Make();
            power.Ac = false;
            game = "FC26";
            assert(boost.Check() == GameBoostCheck.NoPower && !boost.RaiseNow() && power.Writes == 0, "Jugando: sin cargador no cambia la energía");
            game = null;
        }
        var playing = OneClick.Problems([
            new("temporales", OneClickKind.Temporaries, "", "", true, 50L * 1048576),
            new("programa:msedge", OneClickKind.App, "Edge", "", false),
            new("juego", OneClickKind.Game, "Juego", "", true)]);
        assert(playing[0].Title == "Juego" && playing[1].Title == "Edge" && !playing[1].Suggested, "Jugando: primero el juego, y cerrar programas no se marca solo");
        assert(GameList.NameFrom(@"D:\Juegos\Mi Juego.exe") == "Mi Juego" && GameList.Display("FC26") == "FC 26", "Juego: nombre desde el ejecutable");
        foreach (var bad in new[] { @"C:\Windows\explorer.exe", @"D:\a.lnk" })
        {
            bool refused = false;
            try
            {
                GameList.NameFrom(bad);
            }
            catch (InvalidOperationException) { refused = true; }
            assert(refused, "Juego: rechaza " + Path.GetFileName(bad));
        }
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        assert(GameList.FirstRunning([self.ProcessName]) is not null && GameList.FirstRunning(["no-existe-" + Guid.NewGuid().ToString("N")]) is null, "Juego: detecta por nombre sin abrir el proceso");
    }
    private static void Watcher(Action<bool, string> assert)
    {
        var watch = new SlowWatch(new());
        for (int i = 0; i < 200; i++)
            assert(watch.Observe(20, 45) is null, "Vigilante: uso normal sin avisos");
        assert(watch.Baseline.Cpu is > 15 and < 25 && watch.Baseline.Memory is > 40 and < 50, "Vigilante: aprende lo normal");
        for (int i = 0; i < 10; i++)
            watch.Observe(100, 45);
        assert(watch.Observe(20, 45) is null && watch.Baseline.Cpu < 25, "Vigilante: un pico corto no avisa ni cambia lo normal");
        string? notice = null;
        int count = 0;
        for (int i = 0; i < 25; i++)
            if (watch.Observe(100, 45) is string text)
            {
                notice = text;
                count++;
            }
        assert(notice is not null && count == 1, "Vigilante: carga mantenida avisa una vez");
        assert(watch.Observe(null, 50) is null, "Vigilante: sin datos no avisa");
        var now = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        var log = NoticePolicy.Mark(new(), now, false);
        assert(!NoticePolicy.Allows(log, now.AddHours(5), false) && NoticePolicy.Allows(log, now.AddHours(5), true) && NoticePolicy.Allows(log, now.AddHours(25), false),
            "Vigilante: un aviso al día, salvo urgencias");
        assert(!NoticePolicy.Allows(NoticePolicy.Mark(log, now, true), now.AddHours(5), true), "Vigilante: lo urgente tampoco se repite");
    }
    private static void Watch(Action<bool, string> assert)
    {
        const long G = 1073741824;
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        StartupProgram Program(string id, StartupAdvice advice = StartupAdvice.Remove) => new(id, id, advice, "");
        var calm = new CareFacts(null, new() { ["C"] = 0 }, [Program("a")], [], 40 * G, 0, false);
        var (first, memory) = Care.Decide(calm, CareMemory.Empty, now);
        assert(first.Length == 0 && Care.Status(calm).Level == CareLevel.Good, "Avisos: si todo va bien, silencio y verde");
        var (added, after) = Care.Decide(calm with { Startup = [Program("a"), Program("Spotify"), Program("x", StartupAdvice.Keep)] }, memory, now.AddHours(6));
        assert(added.Length == 1 && added[0] is { Page: "programas" } && added[0].Text.StartsWith("Spotify"), "Avisos: programa nuevo al encender");
        assert(Care.Decide(calm with { Startup = [Program("a"), Program("Spotify")] }, after, now.AddHours(12)).Notices.Length == 0, "Avisos: no repite lo ya dicho");
        var bad = calm with { BrakedAt = .8, DiskErrors = new() { ["C"] = 16 }, Problems = ["Uno", "Dos"], LostBytes = 6 * G };
        var (many, told) = Care.Decide(bad, memory, now.AddHours(6));
        assert(many.Length == 2 && many.Count(n => n.Urgent) == 1 && many[0].Text.Contains("por qué") && Care.Status(bad).Level == CareLevel.Urgent, "Avisos: uno urgente y uno normal como máximo");
        var (later, _) = Care.Decide(bad, told, now.AddHours(12));
        assert(later.All(n => n.Key != "procesador") && later.Any(n => n.Key.StartsWith("disco-C")), "Avisos: lo pendiente sale después, sin repetir");
        assert(Care.Decide(calm, memory, now.AddDays(8)).Notices is [{ Key: "semana" }] && Care.Decide(calm, memory, now.AddDays(6)).Notices.Length == 0, "Avisos: resumen una vez por semana");
        var swell = new MemoryWatch();
        (string Process, long Bytes)? alarm = null;
        for (int i = 0; i <= 14; i++)
            alarm ??= swell.Observe(new Dictionary<string, long> { ["hincha"] = G + i * G / 4, ["normal"] = 3 * G + i % 2 * G }, now.AddMinutes(i * 5));
        assert(alarm is { Process: "hincha" }, "Memoria: avisa del programa que no deja de crecer");
        assert(CpuTest.Verdict(new(.8, true), new(3, false)).Title == "Se frena al enchufarlo" && CpuTest.Verdict(new(.8, true), new(.8, true)).Title == "Se frena con y sin cargador" && CpuTest.Verdict(new(3, false), new(3, false)).Title == "Ahora va bien",
            "Prueba del procesador: distingue cargador y laptop");
        assert(UnusedPrograms.Decode("Uryyb.rkr") == "Hello.exe" && UnusedPrograms.Expand(@"{6D809377-6AF0-444B-8957-A3773F02200E}\A\b.exe").EndsWith(@"\A\b.exe") && !UnusedPrograms.Expand(@"{6D809377-6AF0-444B-8957-A3773F02200E}\A").StartsWith('{'), "Sin usar: lee el registro de uso de Windows");
        var today = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc);
        var unused = UnusedPrograms.Match([new("1", "Viejo", "", @"C:\Viejo\"), new("2", "Nuevo", "", @"C:\Nuevo"), new("3", "Sin dato", "", @"C:\Otro"), new("4", "Raíz", "", @"C:\")],
            new Dictionary<string, DateTime> { [@"C:\Viejo\v.exe"] = today.AddDays(-200), [@"C:\Nuevo\n.exe"] = today.AddDays(-3) }, today);
        assert(unused.Length == 1 && unused[0].Name == "Viejo", "Sin usar: solo afirma lo que sabe");
        var folder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var part in new[] { @"Default\Cache\Cache_Data", @"Default\Code Cache", @"Default\Local Storage", @"Profile 1\Cache", @"Otra\Cache", "ShaderCache" })
                Directory.CreateDirectory(Path.Combine(folder, part));
            var caches = SpaceCleaner.CacheFolders(folder).Select(c => Path.GetRelativePath(folder, c)).Order().ToArray();
            assert(caches.SequenceEqual([@"Default\Cache", @"Default\Code Cache", @"Profile 1\Cache", "ShaderCache"]), "Limpieza: solo cachés, nunca datos del navegador · " + string.Join(", ", caches));
            var updater = Path.Combine(folder, "app-updater");
            Directory.CreateDirectory(Path.Combine(updater, "pending"));
            foreach (var name in new[] { "installer.exe", @"pending\viejo.exe", @"pending\nuevo.exe", "datos.json" })
                File.WriteAllText(Path.Combine(updater, name), "x");
            foreach (var name in new[] { "installer.exe", @"pending\viejo.exe", "datos.json" })
            {
                File.SetCreationTimeUtc(Path.Combine(updater, name), DateTime.UtcNow.AddDays(-9));
                File.SetLastWriteTimeUtc(Path.Combine(updater, name), DateTime.UtcNow.AddDays(-9));
            }
            assert(SpaceCleaner.Installers(folder).Select(f => f.Name).Order().SequenceEqual(["installer.exe", "viejo.exe"]), "Limpieza: instaladores viejos sí, recientes y datos no");
        }
        finally { Directory.Delete(folder, true); }
        using var icon = typeof(ConfigMiPC.MainWindow).Assembly.GetManifestResourceStream("ConfigMiPC.icono.ico");
        assert(icon is { Length: > 1000 }, "Logo: incluido en la app");
    }
    // Windows desechable de GitHub: cerrar y reabrir un programa, segundo plano con directiva y limpieza de instaladores.
    private static void RealSpace(Action<bool, string> assert)
    {
        var updater = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "prueba-configmipc-updater");
        try
        {
            Directory.CreateDirectory(updater);
            var file = Path.Combine(updater, "installer.exe");
            using (var stream = File.Create(file))
                stream.SetLength(120L * 1048576);
            File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-9));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-9));
            var item = SpaceCleaner.Find(CancellationToken.None).Single(i => i.Key == SpaceCleaner.Key + "instaladores");
            assert(File.Exists(file) && item.Bytes >= 120L * 1048576, "Limpieza real: buscar solo mira");
            var result = OneClick.Apply([item], CancellationToken.None);
            assert(result.Pending.Length == 0 && !File.Exists(file) && result.Done.Length == 1 && result.Space is not null, "Limpieza real: borra y muestra el antes y después · " + result.Space + string.Join(" | ", result.Pending));
        }
        finally { Directory.Delete(updater, true); }
        const string policy = @"SOFTWARE\Policies\BraveSoftware\Brave";
        using var machine = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        BackgroundApps.Set("brave", true);
        using (var key = machine.OpenSubKey(policy))
            assert(key?.GetValue("BackgroundModeEnabled") is 0, "Segundo plano real: se apaga");
        BackgroundApps.Set("brave", false);
        using (var key = machine.OpenSubKey(policy))
            assert(key?.GetValue("BackgroundModeEnabled") is null, "Segundo plano real: vuelve a como estaba");
        assert(ProcessTable.Memory().Values.Any(m => m > 10L * 1048576), "Memoria real: lee lo que gasta cada programa");
        assert(UserIdle.Time() >= TimeSpan.Zero && !DiskHealth.CareOff(), "Disco real: mantenimiento del SSD comprobado");
        Console.WriteLine("SIN USAR: " + string.Join(", ", UnusedPrograms.Read(CancellationToken.None).Select(p => p.Name)));
        var facts = Care.Read(OneClick.Review(CancellationToken.None, 5), [], CancellationToken.None);
        Console.WriteLine($"CUIDADO: {Care.Status(facts)} · {string.Join(" | ", facts.Problems)}");
    }
    private static void Startup(Action<bool, string> assert)
    {
        static StartupProgram D(string name, string command = "") => StartupPrograms.Describe("x", name, command);
        assert(StartupPrograms.PackageName("5319275A.WhatsAppDesktop_cv1g1gvanyjgm") == "Whats App Desktop" && D("Whats App Desktop", "5319275A.WhatsAppDesktop_cv1g1gvanyjgm") is { Name: "WhatsApp", Advice: StartupAdvice.Remove },
            "Encendido: reconoce WhatsApp de la Tienda");
        assert(D("Dropbox", @"C:\Program Files (x86)\Dropbox\Client\Dropbox.exe") is { Advice: StartupAdvice.Decide, Offer: true } && D("RtkAudUService", @"C:\x\RtkAudUService64.exe").Advice == StartupAdvice.Keep &&
            D("SecurityHealth", @"C:\Windows\system32\SecurityHealthSystray.exe").Advice == StartupAdvice.Keep && D("Cross Device", "MicrosoftWindows.CrossDevice_cw5n1h2txyewy") is { Name: "Dispositivos móviles", Advice: StartupAdvice.Decide } &&
            D("Raro", @"C:\x\raro.exe") is { Advice: StartupAdvice.Decide, Offer: false }, "Encendido: dice qué quitar, qué decidir y qué dejar");
        var problems = OneClick.Problems([
            new("inicio:a", OneClickKind.Startup, "", "Déjalo si lo usas.", false, Program: D("Dropbox")),
            new("inicio:b", OneClickKind.Startup, "", "", true, Program: D("WhatsApp", "WhatsApp.exe")),
            new("hibernacion", OneClickKind.Hibernation, "La hibernación ocupa 12,7 GB en C", "", true)]);
        assert(problems.Length == 3 && problems[0].Title.StartsWith("La hibernación") && problems[1].Title.StartsWith("WhatsApp") && problems[2] is { Suggested: false } && problems[2].Title.StartsWith("Dropbox"),
            "Inicio: hibernación, WhatsApp y Dropbox sin marcar");
        const long G = 1073741824;
        assert(!OneClick.Tight(37 * G, 118 * G) && OneClick.Tight(20 * G, 118 * G), "Disco C: con 37 GB libres no alarma");
        assert(DiskHealth.Parse(@"<Data>\Device\Harddisk1\DR1</Data><Data>\Device\Harddisk0\DR0</Data>").SequenceEqual([1, 0]) && DiskHealth.Parse("").Length == 0, "Errores de disco: sabe de qué disco son");
        SystemDiskAnalysis Disk(int days, params DiskSize[] folders) => new(DateTimeOffset.Now.AddDays(days), @"C:\", 118 * G, 37 * G, 0, 0, 0, 0, 0, 0, false, 1, folders, [], []);
        var grown = SystemDiskAnalyzer.Grown(Disk(-10, new(@"C:\Users", 10 * G, 1), new(@"C:\Users\a", 9 * G, 1), new(@"C:\Windows", 20 * G, 1)),
            Disk(0, new(@"C:\Users", 13 * G, 1), new(@"C:\Users\a", 12 * G, 1), new(@"C:\Windows", 30 * G, 1)));
        assert(grown.Length == 1 && grown[0].Path == @"C:\Users\a" && grown[0].Bytes == 3 * G, "Espacio: dice qué carpeta creció, sin repetir ni contar Windows");
    }
    // En el Windows desechable de GitHub: apps de la Tienda, programas del equipo con administrador y carpeta de inicio.
    private static void RealStartup(Action<bool, string> assert)
    {
        const string store = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\Prueba.WhatsAppPrueba_abc", run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Raro prueba.cmd");
        using var machine = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32);
        using var wide = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        try
        {
            using (var task = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(store + @"\Inicio"))
                task.SetValue("State", 2);
            using (var key = machine.CreateSubKey(run))
                key.SetValue("Dropbox prueba", "\"C:\\x\\Dropbox.exe\" /systemstartup");
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            File.WriteAllText(link, "rem");
            var all = StartupPrograms.Read();
            foreach (var p in all)
                Console.WriteLine($"ENCENDIDO: {p.Id} · {p.Name} · {p.Advice}");
            var mine = all.Where(p => p.Id.Contains("prueba", StringComparison.OrdinalIgnoreCase)).ToArray();
            assert(mine.Length == 3 && mine.Any(p => p is { Name: "WhatsApp", Advice: StartupAdvice.Remove }) && mine.Any(p => p is { Name: "Dropbox", Admin: true }), "Encendido real: ve la Tienda, el equipo y la carpeta de inicio");
            foreach (var p in mine)
                StartupPrograms.Disable(p);
            assert(!StartupPrograms.Read().Any(p => mine.Any(m => m.Id == p.Id)) && StartupPrograms.Journal().Length == 3 && File.Exists(link), "Encendido real: los quita sin borrar nada");
            foreach (var p in mine)
                StartupPrograms.Restore(p.Id);
            assert(mine.All(m => StartupPrograms.Read().Any(p => p.Id == m.Id)) && StartupPrograms.Journal().Length == 0, "Encendido real: los devuelve todos");
            var item = OneClick.Review(CancellationToken.None, 5).Items.Single(i => i.Program?.Id.Contains("WhatsAppPrueba") == true);
            var result = OneClick.Apply([item], CancellationToken.None);
            assert(result.Pending.Length == 0 && StartupPrograms.Read().All(p => p.Id != item.Program!.Id), "Encendido real: Optimizar quita una app de la Tienda · " + string.Join(" | ", result.Pending));
            var undone = OneClick.Undo(CancellationToken.None);
            assert(undone.Pending.Length == 0 && StartupPrograms.Read().Any(p => p.Id == item.Program!.Id), "Encendido real: Deshacer la devuelve · " + string.Join(" | ", undone.Pending));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(store, false);
            using (var key = machine.OpenSubKey(run, true))
                key?.DeleteValue("Dropbox prueba", false);
            using (var key = wide.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", true))
                key?.DeleteValue("Dropbox prueba", false);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", true))
                key?.DeleteValue("Raro prueba.cmd", false);
            File.Delete(link);
        }
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        assert(DiskHealth.NumberOf(root) is >= 0 && DiskHealth.Errors(root, CancellationToken.None) >= 0, "Errores de disco reales: lee el registro de Windows sin fallar");
        Console.WriteLine($"HIBERNACIÓN: activada {Hibernation.Enabled()} · {OneClick.SizeText(Hibernation.Bytes())}");
        if (!Hibernation.Enabled() || Hibernation.Bytes() == 0)
            return;
        Hibernation.Set(false);
        assert(!Hibernation.Enabled() && Hibernation.Bytes() == 0, "Hibernación real: se quita");
        Hibernation.Set(true);
        assert(Hibernation.Enabled(), "Hibernación real: vuelve a activarse");
    }
    private static void Diagnose(Action<bool, string> assert)
    {
        var now = DateTimeOffset.Now;
        CpuTrial plugged = new(now, true, false), both = new(now, true, true);
        var facts = new BrakeFacts(.8, true, 100);
        assert(BrakeCause.Explain(facts) is { Certainty: Certainty.Unknown, Next: NextStep.CpuTest } unsure && unsure.WhyText.Contains("aún no lo sé"), "Diagnóstico: sin pruebas no culpa a nadie");
        assert(BrakeCause.Explain(facts with { WindowsPercent = 30, Trial = plugged }) is { Certainty: Certainty.Sure } cap && cap.Why.Contains("30 %"), "Diagnóstico: un tope de Windows se ve primero");
        assert(BrakeCause.Explain(facts with { WindowsPercent = 99, Trial = plugged }).Why.Contains("al enchufarla"), "Diagnóstico: un tope leve no explica el freno");
        assert(BrakeCause.Explain(facts with { Trial = plugged }) is { Certainty: Certainty.Likely, Next: NextStep.PowerReset } reset && !reset.Why.Contains("cargador"), "Diagnóstico: recuerda la prueba y propone el reinicio de energía");
        assert(BrakeCause.Explain(facts with { Trial = plugged, ResetDone = true }) is { Next: NextStep.None } after && after.Fix.Contains("vatios"), "Diagnóstico: tras el reinicio da el siguiente paso, no lo repite");
        assert(BrakeCause.Explain(facts with { Draining = true }).Why.Contains("la batería baja"), "Diagnóstico: reconoce que falta energía");
        assert(BrakeCause.Explain(facts with { Trial = both, BatteryHealth = .4, ResetDone = true }) is var worn && worn.Why.Contains("40 %") && worn.Fix.Contains("técnico"), "Diagnóstico: con y sin cargador mira la batería");
        assert(BrakeCause.Explain(facts with { Plugged = false, Trial = plugged }).Next == NextStep.CpuTest, "Diagnóstico: una prueba que no coincide con lo de ahora no cuenta");
        assert(BrakeCause.Explain(facts with { Firmware = true }) is { Certainty: Certainty.Likely, Next: NextStep.CpuTest }, "Diagnóstico: aviso de la propia laptop");
        assert(BatteryState.FromRate(int.MinValue) is null && BatteryState.FromRate(-12000) == -12 && new BatteryState(true, -12).Draining && !new BatteryState(false, -12).Draining && !new BatteryState(true, null).Draining,
            "Batería: solo cuenta si baja estando enchufado");
        assert(BatteryState.ParseHealth("<DesignCapacity>50000</DesignCapacity><FullChargeCapacity>20000</FullChargeCapacity>") == .4 && BatteryState.ParseHealth("<Batteries />") is null, "Batería: lee cuánto guarda");
        var folder = Directory.CreateTempSubdirectory("configmipc-prueba");
        try
        {
            var db = new LocalDatabase(Path.Combine(folder.FullName, "a.db"));
            assert(BrakeCause.Trial(db) is null, "Diagnóstico: sin prueba anterior");
            HistoryWriter.Add("Hecho", "Prueba del procesador", "Es el cargador o su conexión.", db);
            assert(BrakeCause.Trial(db) is { PluggedBraked: true, BatteryBraked: false }, "Diagnóstico: aprovecha la prueba que ya se hizo");
        }
        finally { folder.Delete(true); }
    }
    private sealed class FakeWay(string name, double speed, bool works = true, string? why = null) : IBrakeWay
    {
        internal static double Now = .8;
        internal bool Kept, Closed;
        internal int Used;
        public string Name => name;
        public bool Installed => Kept;
        public string? Release(CancellationToken token)
        {
            Used++;
            if (why == "error")
                throw new IOException("falló");
            if (why is null)
                Now = works ? speed : .8;
            return why;
        }
        public void Restore() => Now = .8;
        public void Keep() => Kept = true;
        public void Dispose() => Closed = true;
    }
    private static void ReleaseBrake(Action<bool, string> assert)
    {
        BrakeFixResult Run(FakeWay a, FakeWay b, string? preferred = null, CancellationToken token = default)
        {
            FakeWay.Now = .8;
            return BrakeFix.Run([a, b], () => new(FakeWay.Now, FakeWay.Now < 1.3), _ => { }, preferred, 0, token);
        }
        FakeWay one = new("a", 3.9), two = new("b", 3.9);
        assert(Run(one, two) is { Chosen: "a", After: 3.9, Tries.Length: 2 } && one.Kept && !two.Kept && one.Closed && two.Closed && FakeWay.Now == 3.9, "Freno: prueba las dos y se queda con una");
        (one, two) = (new("a", 2), new("b", 3.9));
        assert(Run(one, two) is { Chosen: "b" } && FakeWay.Now == 3.9, "Freno: gana la más rápida");
        (one, two) = (new("a", 3.9, why: "sin permiso"), new("b", 3.9, works: false));
        assert(Run(one, two) is { Chosen: null, Installed: false } none && none.Tries.All(t => !t.Works) && none.Tries[0].Why == "sin permiso" && FakeWay.Now == .8 && one.Closed && two.Closed, "Freno: si ninguna sirve, lo dice y queda como estaba");
        (one, two) = (new("a", 3.9, why: "error"), new("b", 3.9));
        assert(Run(one, two) is { Chosen: "b" }, "Freno: si una falla, sigue con la otra");
        (one, two) = (new("a", 3.9), new("b", 3.9));
        assert(Run(one, two, "b") is { Chosen: "b", Tries.Length: 1 } && one.Used == 0 && one.Closed, "Freno: la que ya funcionó va directa");
        (one, two) = (new("a", 3.9), new("b", 3.9));
        using (var stop = new CancellationTokenSource())
        {
            FakeWay.Now = .8;
            bool stopped = false;
            try { BrakeFix.Run([one, two], () => new(FakeWay.Now, FakeWay.Now < 1.3), text => { if (text.StartsWith("Mido la velocidad con")) stop.Cancel(); }, null, 0, stop.Token); }
            catch (OperationCanceledException) { stopped = true; }
            assert(stopped && FakeWay.Now == .8 && one.Closed && two.Closed, "Freno: al cancelar lo deja como estaba");
        }
        var now = DateTimeOffset.Now;
        BrakeFixResult failed = new(now, .8, .8, [], null);
        assert(BrakeFix.Offer(null, now) && !BrakeFix.Offer(failed, now) && BrakeFix.Offer(failed with { Date = now.AddDays(-8) }, now) && BrakeFix.Offer(failed with { Chosen = "a" }, now), "Freno: no insiste si ya falló");
        var facts = new BrakeFacts(.8, true, 100, Trial: new(now, true, false), Offer: true);
        assert(BrakeCause.Explain(facts).Next == NextStep.Release && BrakeCause.Explain(facts with { Plugged = false }).Next != NextStep.Release && BrakeCause.Explain(facts with { WindowsPercent = 30 }).Next != NextStep.Release, "Freno: solo se ofrece enchufado y si no es Windows");
        assert(BrakeCause.Explain(facts with { Offer = false, Tried = true, ResetDone = true }) is { Next: NextStep.None } after && after.Fix.StartsWith("Ya probé a quitar el freno") && after.Fix.Contains("cargador"), "Freno: si no se pudo, sigue el cargador");
        assert(typeof(BrakeFix).Assembly.GetManifestResourceInfo("ConfigMiPC.freno.sys") is not null, "Freno: el controlador va dentro de la app");
    }
    private sealed class FakeProbe(Func<MatchSample?> next) : IMatchProbe
    {
        internal bool Closed;
        public MatchSample? Read(string game) => next();
        public void Dispose() => Closed = true;
    }
    private static void Match(Action<bool, string> assert)
    {
        var start = new DateTimeOffset(2026, 12, 26, 18, 0, 0, TimeSpan.Zero);
        MatchReport? Build(MatchSample s, int count = 20, Func<int, MatchSample, MatchSample>? vary = null) =>
            MatchReport.Build("FC 26", Enumerable.Range(0, count).Select(i => (vary?.Invoke(i, s) ?? s) with { At = start.AddSeconds(i * 30) }).ToArray());
        var good = new MatchSample(start, true, 140, 2592, 55, Graphics: GraphicsUse.Fast, GpuUse: 96, GpuHeat: 74, VideoUsed: 2500, VideoTotal: 4096, Memory: 45, Plugged: true, Watts: 5,
            Program: "Code", ProgramUse: 3, Disk: "C:", DiskBusy: 10, DiskDelay: 2, Ping: 40, Lost: false);
        assert(Build(good) is { Problems.Length: 0, Title: "Tu PC rindió bien", Draining: false } fine && fine.Numbers.Contains("96 %") && fine.Numbers.Contains("74 °C"), "Partida: si todo va bien, lo dice sin inventar problemas");
        assert(Build(good, 4) is null, "Partida: con pocas medidas no afirma nada");
        assert(Build(new(start)) is { Problems.Length: 0, Numbers: "" }, "Partida: lo que no se pudo medir no cuenta como fallo");
        var slow = good with { Performance = 31, Load = 80, Watts = -15 };
        assert(Build(slow) is { BrakedAt: null }, "Partida: un freno sin confirmar no se afirma");
        var braked = Build(slow, 20, (i, s) => i == 0 ? s with { Confirmed = .8 } : s);
        assert(braked is { BrakedAt: not null, Draining: true, Problems.Length: 1 } && braked.Problems[0].What.Contains("GHz") && braked.Problems[0].Why.Contains("la batería baja"), "Partida: une el freno con la falta de energía");
        assert(Build(good with { Performance = 31, Load = 10 }, 20, (i, s) => i == 0 ? s with { Confirmed = .8 } : s) is { BrakedAt: null }, "Partida: con poco trabajo no está frenado");
        string First(MatchSample s, Func<int, MatchSample, MatchSample>? vary = null) => Build(s, 20, vary)!.Problems.FirstOrDefault()?.What ?? "";
        assert(First(good with { Graphics = GraphicsUse.Slow }).Contains("gráfica lenta"), "Partida: gráfica lenta");
        assert(Build(good with { GpuHot = true })!.Problems[0].Why.Contains("calentó") && Build(good with { GpuPower = true })!.Problems[0].Why.Contains("energía"), "Partida: por qué se frena la gráfica");
        assert(First(good with { VideoUsed = 4050 }).Contains("memoria de la gráfica") && First(good with { Memory = 94 }).Contains("RAM"), "Partida: memorias llenas");
        assert(First(good with { Plugged = false, Watts = -40 }).Contains("sin cargador") && First(good with { Watts = -9 }).Contains("batería bajó"), "Partida: energía");
        assert(Build(good with { ProgramUse = 20 })!.Problems[0] is { Next: NextStep.Games } app && app.Why.Contains("VS Code") && First(good, (i, s) => i == 3 ? s with { ProgramUse = 90 } : s) == "", "Partida: un programa que estorba siempre, no un pico");
        assert(MatchReport.Build("FC 26", Enumerable.Repeat(good with { ProgramUse = 20 }, 10).ToArray(), null, true)!.Problems[0] is { Next: NextStep.None } self && self.Fix.Contains("npm start"), "Partida: con npm start no ofrece cerrar VS Code");
        assert(Build(good with { Program = "MsMpEng", ProgramUse = 20 })!.Problems[0] is { Next: NextStep.None } win && win.Fix.Contains("Windows"), "Partida: lo de Windows no se manda cerrar");
        assert(First(good with { DiskBusy = 97, DiskDelay = 120 }) == "El disco C no dio abasto" && First(good with { DiskBusy = 97 }) == "", "Partida: disco saturado de verdad");
        assert(First(good, (i, s) => i % 5 == 0 ? s with { Ping = null, Lost = true } : s).Contains("cortes") && First(good with { Ping = null, Lost = true }) == "" && First(good with { Ping = 220 }).Contains("lento"), "Partida: internet, sin culpar si no se puede medir");
        assert(Build(good with { Graphics = GraphicsUse.Slow, GpuHot = true, Memory = 95, ProgramUse = 30, Ping = 300 })!.Problems.Length == 3, "Partida: tres problemas como máximo");
        assert(Build(slow with { Front = false }, 20, (i, s) => i < 10 ? good : s with { Confirmed = .8 }) is { Problems.Length: 0 }, "Partida: minimizado no cuenta");
        assert(MatchReport.Length(TimeSpan.FromMinutes(80)) == "1 h 20 min" && MatchReport.Length(TimeSpan.FromMinutes(45)) == "45 min", "Partida: duración en palabras");
        assert(MatchProbe.ParseNvidia("68, 0x0000000000000004, 45, 3000, 4096\r\n") is { Celsius: 68, Hot: false, Power: false, Use: 45, UsedMB: 3000, TotalMB: 4096 } &&
            MatchProbe.ParseNvidia("90, 0x00000000000000A0, 45, 3000, 4096") is { Hot: true, Power: true } && MatchProbe.ParseNvidia("[N/A], [N/A], [N/A], 1, 2") is { Celsius: null, Hot: false } && MatchProbe.ParseNvidia("error") is null,
            "Partida: entiende los datos de la NVIDIA");

        // Principio y fin: con el reloj y el juego simulados.
        var store = new MemoryStore();
        string? game = null;
        var now = start;
        FakeProbe? opened = null;
        int read = 0;
        MatchWatch Watcher() => new(store, () => game, () => opened = new(() => read++ == 0 ? null : good), () => now);
        var watch = Watcher();
        MatchReport? Pass(int seconds)
        {
            now = now.AddSeconds(seconds);
            return watch.Tick();
        }
        assert(Pass(10) is null && opened is null, "Partida: sin juego no mide");
        game = "FC26";
        for (int i = 0; i < 40; i++)
            Pass(10);
        assert(read is >= 13 and <= 14, "Partida: mide cada 30 segundos · " + read);
        watch.Pause();
        assert(opened is { Closed: true } && store.Data.ContainsKey(MatchWatch.ProgressKey), "Partida: al cerrar la app guarda lo medido");
        watch = Watcher();
        read = 0;
        for (int i = 0; i < 12; i++)
            Pass(10);
        game = null;
        assert(Pass(10) is null, "Partida: un reinicio breve del juego no la termina");
        var ended = Pass(10);
        assert(ended is { Game: "FC 26", Problems.Length: 0 } && ended.Started < start.AddMinutes(1) && ended.Ended > start.AddMinutes(7) && store.Read<MatchReport>(MatchWatch.ReportKey) is { Seen: false }, "Partida: al terminar deja el resumen completo");
        assert(Pass(10) is null && store.Read<MatchProgress>(MatchWatch.ProgressKey) is null, "Partida: el resumen sale una sola vez");
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            RealMatch(assert);
    }
    // Las medidas de verdad en este Windows y lo que cuestan.
    private static void RealMatch(Action<bool, string> assert)
    {
        using var probe = new MatchProbe();
        assert(probe.Read("FC26") is null, "Partida real: la primera lectura prepara");
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        MatchSample? sample = null;
        const int Times = 10;
        var before = self.TotalProcessorTime;
        for (int i = 0; i < Times; i++)
        {
            Thread.Sleep(1200);
            sample = probe.Read("FC26");
        }
        self.Refresh();
        var each = (self.TotalProcessorTime - before).TotalMilliseconds / Times;
        Console.WriteLine($"PARTIDA REAL: {sample}");
        Console.WriteLine($"CONSUMO DE LA PARTIDA: {each:N0} ms de procesador por medida · {each / 30000 / Environment.ProcessorCount:P3} con una cada 30 s");
        assert(sample is { Performance: > 0, Megahertz: > 0, Load: >= 0, Memory: > 0, Program: not null, DiskBusy: >= 0 }, "Partida real: Windows da las medidas");
        assert(each < 600, "Partida real: medir casi no gasta");
        _ = BatteryState.Read();
        _ = BatteryState.Health(CancellationToken.None);
        assert(BrakeCause.Read(.8, CancellationToken.None) is { Gigahertz: .8 } real && BrakeCause.Explain(real).Fix.Length > 0, "Diagnóstico real: junta las pruebas sin fallar");
    }
    private static void Playing(Action<bool, string> assert)
    {
        assert(GameTweaks.WithFastGpu(null) == "GpuPreference=2;" && GameTweaks.WithFastGpu("AutoHDREnable=1;GpuPreference=1;") == "AutoHDREnable=1;GpuPreference=2;",
            "Gráfica: elige la potente y conserva lo demás");
        assert(GameGraphics.Decide((12, 80)) == GraphicsUse.Fast && GameGraphics.Decide((70, 0)) == GraphicsUse.Slow && GameGraphics.Decide((3, 1)) == GraphicsUse.Unknown &&
            GameGraphics.Decide((null, null)) == GraphicsUse.Unknown, "Gráfica: solo afirma lo que está claro");
        assert(GameGraphics.Parse("87, 0x0000000000000020\r\n") is { Slowed: true, Celsius: 87 } && GameGraphics.Parse("70, 0x0000000000000004") is { Slowed: false } &&
            GameGraphics.Parse("[N/A], [N/A]") is null && GameGraphics.Parse("70, [N/A]") is null && GameGraphics.Parse("") is null, "Calor: distingue calor de otros límites");
        assert(OneClick.Slowed(70, 80) && !OneClick.Slowed(70, 10) && !OneClick.Slowed(150, 90) && !OneClick.Slowed(null, 90), "Calor: el procesador en reposo no cuenta como frenado");
        assert(OneClick.Braked(30.8, .8) && !OneClick.Braked(null, .8) && !OneClick.Braked(30.8, 3.5) && !OneClick.Braked(120, .8) &&
            Math.Abs(SpeedProbe.Gigahertz(187.5) - .8) < .01, "Procesador frenado: exige dos medidas de acuerdo");
        assert(OneClick.UseText([new("Code", 18), new("MsMpEng", 7)]) == "Lo que más procesador usa: VS Code (18 %) y el antivirus de Windows (7 %). Cierra VS Code si no lo necesitas." &&
            !OneClick.UseText([new("EAAntiCheat.GameService", 20), new("Code", 5)]).Contains("Cierra") &&
            OneClick.UseText([new("MsMpEng", 30)]).Contains("suele bajar solo") && OneClick.UseText([new("raro", 30)]).Contains("déjalo") && OneClick.UseText([]) == "Ninguno gasta de más.", "Programas: dice quién gasta en palabras sencillas");
        assert(string.Equals(ProcessTable.PathOf(Environment.ProcessId), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase),
            "Programas: conoce la ruta sin abrir el proceso · " + ProcessTable.PathOf(Environment.ProcessId));
        using (var stop = new CancellationTokenSource())
        {
            var busy = Task.Run(() => { while (!stop.IsCancellationRequested) { } });
            var uses = ProcessTable.Measure(CancellationToken.None, 1000);
            stop.Cancel();
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            var mine = uses.FirstOrDefault(u => string.Equals(u.Name, self.ProcessName, StringComparison.OrdinalIgnoreCase))?.Percent ?? 0;
            var expected = 100d / Environment.ProcessorCount;
            assert(mine > expected * .5 && uses.Sum(u => u.Percent) <= 105, $"Programas: mide el procesador de verdad · {mine:N1} de {expected:N1} esperado");
        }
        var folder = @"Software\ConfigMiPC-prueba-" + Guid.NewGuid().ToString("N") + "\\";
        const string dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", game = @"C:\Juegos\FC26.exe";
        try
        {
            var tweaks = new GameTweaks(new MemoryStore(), folder);
            assert(!tweaks.RecordsAlways && !tweaks.ModeOff && !tweaks.UsesFastGpu(game), "Ajustes: sin datos no inventa problemas");
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(folder + dvr))
                key.SetValue("HistoricalCaptureEnabled", 1);
            assert(tweaks.RecordsAlways, "Ajustes: detecta la grabación automática");
            tweaks.Apply(GameTweaks.Recording);
            tweaks.Apply(GameTweaks.Gpu + game);
            assert(!tweaks.RecordsAlways && tweaks.UsesFastGpu(game) && tweaks.Journal().Length == 2, "Ajustes: los cambia y guarda lo anterior");
            tweaks.Restore(GameTweaks.Recording);
            tweaks.Restore(GameTweaks.Gpu + game);
            assert(tweaks.RecordsAlways && !tweaks.UsesFastGpu(game) && tweaks.Journal().Length == 0, "Ajustes: los devuelve como estaban");
            tweaks.Apply(GameTweaks.Recording);
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(folder + dvr))
                key.SetValue("HistoricalCaptureEnabled", 2);
            tweaks.Restore(GameTweaks.Recording);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(folder + dvr))
                assert(key!.GetValue("HistoricalCaptureEnabled") is 2, "Ajustes: respeta un cambio hecho por ti");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(folder.TrimEnd('\\'), false); }
    }
    private static void Rules(Action<bool, string> assert)
    {
        static StartupEntry Entry(string name, string command) => new(name, command, Microsoft.Win32.RegistryValueKind.String);
        assert(StartupReview.KnownName(Entry("Discord", "\"C:\\x\\Update.exe\" --processStart Discord.exe")) == "Discord" &&
            StartupReview.KnownName(Entry("abc", "\"C:\\Program Files\\Steam\\steam.exe\" -silent")) == "Steam", "Inicio de Windows: reconoce programas opcionales");
        assert(StartupReview.KnownName(Entry("SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe")) is null &&
            StartupReview.KnownName(Entry("OneDrive", @"C:\x\OneDrive.exe")) is null && StartupReview.KnownName(Entry("ThreadMaster", @"C:\steam tools\threadmaster.exe")) is null,
            "Inicio de Windows: no propone seguridad, nube ni desconocidos");
        assert(SpeedProbe.Change(100, 80) == 25 && SpeedProbe.Change(100, 98) == 0 && SpeedProbe.Change(80, 100) == -20 && SpeedProbe.Change(0, 5) == 0,
            "Medición: distingue mejora, igual y peor");
        var power = new FakePower();
        power.Cpu(PowerIds.Balanced, 80, 1);
        var engine = new OptimizationEngine(power, new MemoryStore(), () => OptimizationContext.Neutral);
        var items = OneClick.Energy(engine);
        assert(items.Length == 2 && items.Single(i => i.Key == OptimizationCategories.Energy).Suggested && !items.Single(i => i.Key == OptimizationCategories.CpuLimits).Suggested && power.Writes == 0,
            "Optimizar: revisar no cambia nada y el límite de calor no se marca solo");
        engine.SavePolicy([OptimizationCategories.Energy, OptimizationCategories.CpuLimits], false);
        engine.Apply("Manual", CancellationToken.None, [OptimizationCategories.Energy]);
        assert(power.Mode == PowerIds.ModeBestPerformance && power.Values[(PowerIds.Balanced, PowerIds.ProcessorMaximum)] == 80, "Optimizar: aplica solo lo aceptado");
        var many = OneClick.Problems([
            new("papelera", OneClickKind.Bin, "", "", false, 50L * 1048576),
            new("temporales", OneClickKind.Temporaries, "", "", true, 50L * 1048576),
            .. items,
            new("inicio:a", OneClickKind.Startup, "", "", true, Startup: Entry("Discord", "\"C:\\x\\Discord.exe\"")),
            new("inicio:b", OneClickKind.Startup, "", "", true, Startup: Entry("Spotify", "\"C:\\x\\Spotify.exe\""))]);
        assert(many.Length == 5 && many[0].Items.Length == 2 && many[0].Fix.Contains("Discord y Spotify") && many.Take(3).All(p => p.Suggested) && many[^1].Items[0].Kind == OneClickKind.Bin,
            "Analizar: junta los programas y pone primero lo importante");
        assert(new OneClickReview(many.SelectMany(p => p.Items).ToArray(), []).Top.Length == 3, "Analizar: tres problemas a la vez");
        var root = Path.Combine(Path.GetTempPath(), "ConfigMiPC-proyecto-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "app", "video"));
            Directory.CreateDirectory(Path.Combine(root, "viaje"));
            File.WriteAllText(Path.Combine(root, "app", "package.json"), "{}");
            File.WriteAllText(Path.Combine(root, "setup.exe"), "");
            assert(OneClick.InsideProject(Path.Combine(root, "app", "video", "a.mp4"), root) && !OneClick.InsideProject(Path.Combine(root, "viaje", "a.mp4"), root),
                "Optimizar: no propone archivos de proyectos o programas");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Temporaries(Action<bool, string> assert, string mark)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", mark.Replace("ConfigMiPC", "prueba"));
        string At(string name) => Path.Combine(folder, "dentro", name);
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "dentro"));
            foreach (var name in new[] { "viejo.log", "uso.dat", "nuevo.log" })
            {
                File.WriteAllText(At(name), name);
                if (name == "nuevo.log")
                    continue;
                File.SetCreationTimeUtc(At(name), DateTime.UtcNow.AddDays(-40));
                File.SetLastWriteTimeUtc(At(name), DateTime.UtcNow.AddDays(-40));
            }
            var found = OldTemporaries.Find(CancellationToken.None).Files.Where(f => f.StartsWith(folder)).ToArray();
            using (new FileStream(At("uso.dat"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                SafetyGate.Confirmed(() => OldTemporaries.Remove(CancellationToken.None));
            assert(found.Length == 2 && !File.Exists(At("viejo.log")) && File.Exists(At("uso.dat")) && File.Exists(At("nuevo.log")),
                "Optimizar real: borra temporales viejos en subcarpetas y conserva los nuevos o en uso");
        }
        finally { Directory.Delete(folder, true); }
        // La papelera del equipo desechable de GitHub: comprobar que vaciarla funciona sin ventana.
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        RecycleBin.EmptyFromWorker(root);
        assert(RecycleBin.Read(root).Items == 0, "Optimizar real: papelera vacía");
    }
    private sealed class StepLog : IProgress<OneClickStep>
    {
        internal List<OneClickStep> Items { get; } = [];
        public void Report(OneClickStep value) => Items.Add(value);
    }
    // Recorrido completo en Windows: aceptar, comprobar y deshacer.
    private static void Real(Action<bool, string> assert)
    {
        var volume = VolumeService.Read().First(v => v.Eligible && v.Format == "NTFS");
        var before = PreferenceStore.Load();
        var name = "Discord-prueba";
        var mark = "ConfigMiPC-clic-" + Guid.NewGuid().ToString("N");
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", mark, "video.mp4");
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run);
        try
        {
            PreferenceStore.Save(new(volume.Root, volume.Serial!, MigrationNative.VolumeId(volume.Root)));
            key.SetValue(name, "\"C:\\x\\Discord.exe\"");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, new byte[200000]);
            // Sin haber elegido disco: antes esto fallaba en silencio y la app decía «Todo está bien».
            File.Delete(Path.Combine(LocalDatabase.DataFolder, "target.json"));
            var big = Path.Combine(Path.GetDirectoryName(file)!, "grande.mp4");
            using (var stream = File.Create(big))
                stream.SetLength(30L * 1048576);
            var offer = OneClick.FindFiles(1, CancellationToken.None, 10, null, new HashSet<string>());
            assert(offer is { Suggested: true, Target: not null } && offer.Paths!.Length == 1 && offer.Bytes >= 30L * 1048576, "Optimizar real: encuentra archivos y propone el otro disco aunque no lo hayas elegido");
            File.Delete(big);
            var steps = new StepLog();
            var review = OneClick.Review(CancellationToken.None, 5, null, steps);
            assert(steps.Items.Count == 14 && steps.Items.Count(x => x.State == StepState.Running) == 7, "Analizar real: cuenta cada paso");
            steps.Items.Clear();
            foreach (var line in review.Lines)
                Console.WriteLine($"REVISIÓN: {line.Area} · {line.State} · {line.Text}");
            assert(review.Lines.Length == 7 && review.Complete, "Optimizar real: siempre cuenta qué revisó");
            PreferenceStore.Save(new(volume.Root, volume.Serial!, MigrationNative.VolumeId(volume.Root)));
            Temporaries(assert, mark);
            var found = review.Items;
            var startup = found.Single(i => i.Startup?.Name == name);
            assert(key.GetValue(name) is not null && File.Exists(file), "Optimizar real: revisar solo lee");
            var files = new OneClickItem("archivos", OneClickKind.Files, "", "", true, 200000, OneClick.SafeFiles([file]));
            var result = OneClick.Apply([startup, files], CancellationToken.None, steps);
            foreach (var step in steps.Items)
                Console.WriteLine($"PASO {step.Index + 1}/{step.Total}: {step.State} · {step.Text}");
            assert(steps.Items.Count(x => x.State == StepState.Done) == 2 && steps.Items.Any(x => x.Text.StartsWith("Moviendo video.mp4")), "Optimizar real: dice lo que está haciendo");
            assert(result is { Cancelled: false, Pending.Length: 0, Done.Length: 2 } && key.GetValue(name) is null && !File.Exists(file) && OneClick.LastUndo() is not null,
                "Optimizar real: quita del inicio y mueve el archivo · " + string.Join(" | ", result.Pending));
            var undone = OneClick.Undo(CancellationToken.None);
            assert(undone.Pending.Length == 0 && key.GetValue(name) is "\"C:\\x\\Discord.exe\"" && File.Exists(file) && OneClick.LastUndo() is null,
                "Deshacer real: todo vuelve a como estaba · " + string.Join(" | ", undone.Pending));
            assert(OneClick.Review(CancellationToken.None, 5).Items.All(i => i.Startup?.Name != name), "Deshacer real: no vuelve a proponer lo que deshiciste");
            // Ajustes para jugar, de principio a fin con los valores reales de Windows.
            using (var bar = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
            {
                var old = bar.GetValue("AutoGameModeEnabled");
                try
                {
                    bar.SetValue("AutoGameModeEnabled", 0);
                    var mode = OneClick.Review(CancellationToken.None, 5).Items.Single(i => i.Kind == OneClickKind.Tweak);
                    var fixedUp = OneClick.Apply([mode], CancellationToken.None);
                    assert(fixedUp.Pending.Length == 0 && bar.GetValue("AutoGameModeEnabled") is 1, "Jugar real: enciende el Modo Juego · " + string.Join(" | ", fixedUp.Pending));
                    var back = OneClick.Undo(CancellationToken.None);
                    assert(back.Pending.Length == 0 && bar.GetValue("AutoGameModeEnabled") is 0 && OneClick.LastUndo() is null, "Jugar real: deshacer lo devuelve");
                    assert(OneClick.Review(CancellationToken.None, 5).Items.All(i => i.Kind != OneClickKind.Tweak), "Jugar real: no insiste con lo que deshiciste");
                }
                finally
                {
                    if (old is null)
                        bar.DeleteValue("AutoGameModeEnabled", false);
                    else
                        bar.SetValue("AutoGameModeEnabled", old);
                }
            }
            var speed = SpeedProbe.Measure(CancellationToken.None);
            assert(speed is > 1 and < 5000, $"Medición real: {speed:N1} ms · {SpeedProbe.Gigahertz(speed):N1} GHz");
            assert(SpeedProbe.Gigahertz(speed) > 1.3 && review.BrakedAt is null, "Medición real: un equipo normal no sale como frenado");
        }
        finally
        {
            key.DeleteValue(name, false);
            foreach (var folder in new[] { Path.GetDirectoryName(file)!, Path.Combine(volume.Root, "Documentos", mark) }.Where(Directory.Exists))
                Directory.Delete(folder, true);
            if (before is null)
                File.Delete(Path.Combine(LocalDatabase.DataFolder, "target.json"));
            else
                PreferenceStore.Save(before);
        }
    }
}
