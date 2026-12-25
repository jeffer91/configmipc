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
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            Real(assert);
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
    // Recorrido completo en Windows: aceptar, comprobar y deshacer.
    private static void Real(Action<bool, string> assert)
    {
        var volume = VolumeService.Read().First(v => v.Eligible && v.Format == "NTFS");
        var before = PreferenceStore.Load();
        var name = "Discord-ConfigMiPC-prueba";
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
            var found = OneClick.Review(CancellationToken.None, 5);
            var startup = found.Single(i => i.Startup?.Name == name);
            assert(key.GetValue(name) is not null && File.Exists(file), "Optimizar real: revisar solo lee");
            var files = new OneClickItem("archivos", OneClickKind.Files, "", "", true, 200000, OneClick.SafeFiles([file]));
            var result = OneClick.Apply([startup, files], CancellationToken.None);
            assert(result is { Cancelled: false, Pending.Length: 0, Done.Length: 2 } && key.GetValue(name) is null && !File.Exists(file) && OneClick.LastUndo() is not null,
                "Optimizar real: quita del inicio y mueve el archivo · " + string.Join(" | ", result.Pending));
            var undone = OneClick.Undo(CancellationToken.None);
            assert(undone.Pending.Length == 0 && key.GetValue(name) is "\"C:\\x\\Discord.exe\"" && File.Exists(file) && OneClick.LastUndo() is null,
                "Deshacer real: todo vuelve a como estaba · " + string.Join(" | ", undone.Pending));
            assert(OneClick.Review(CancellationToken.None, 5).All(i => i.Startup?.Name != name), "Deshacer real: no vuelve a proponer lo que deshiciste");
            var speed = SpeedProbe.Measure(CancellationToken.None);
            assert(speed is > 1 and < 5000, $"Medición real: {speed:N1} ms");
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
