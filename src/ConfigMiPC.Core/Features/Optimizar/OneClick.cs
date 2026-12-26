using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum OneClickKind { Energy, Startup, Temporaries, Files, Bin, Game, App, Tweak, Hibernation, Clean }
internal sealed record OneClickItem(string Key, OneClickKind Kind, string Title, string Detail, bool Suggested, long Bytes = 0, string[]? Paths = null,
    StartupEntry? Startup = null, VolumeInfo? Target = null, StartupProgram? Program = null);
// Manual: hay algo que mejorar, pero lo tiene que decidir el usuario.
internal enum ReviewState { Good, Improve, Manual, Unknown }
// Lo que se comprobó en cada parte, para que el usuario siempre vea un resultado.
internal sealed record ReviewLine(string Area, string Text, ReviewState State, string? Page = null);
internal sealed record OneClickReview(OneClickItem[] Items, ReviewLine[] Lines, PlayingNow? Playing = null, double? BrakedAt = null, Diagnosis? Cause = null)
{
    internal int Suggested => Items.Count(i => i.Suggested);
    internal bool Complete => Lines.All(l => l.State != ReviewState.Unknown);
    internal OneClickProblem[] Problems { get; } = OneClick.Problems(Items);
    // Tres a la vez, contando el procesador frenado: lo más importante primero.
    internal OneClickProblem[] Top => Problems.Take(Cause is null ? 3 : 2).ToArray();
}
// Un problema en palabras sencillas y lo que hará «Optimizar» para corregirlo.
internal sealed record OneClickProblem(string Title, string Fix, bool Suggested, OneClickItem[] Items);
internal enum StepState { Running, Done, Attention }
// Lo que se está haciendo ahora mismo, para mostrarlo en pantalla.
internal sealed record OneClickStep(int Index, int Total, string Text, StepState State, string? More = null);
internal sealed record OneClickUndo(DateTimeOffset Date, Guid[] Settings, string[] Startup, Guid[] Files, bool Game = false, string[]? Tweaks = null, bool Hibernation = false)
{
    internal bool Empty => Settings.Length + Startup.Length + Files.Length == 0 && !Game && Tweaks is not { Length: > 0 } && !Hibernation;
}
internal sealed record OneClickResult(string[] Done, string[] Pending, bool Cancelled, string? Space = null, Diagnosis? Cause = null);

// Un solo botón: revisa sin cambiar nada, propone una lista corta y aplica solo lo que el usuario aceptó.
internal static class OneClick
{
    internal const string TweakKey = "ajuste:", FolderKey = "carpeta:";
    private const string UndoKey = "one-click-undo", IgnoredKey = "one-click-ignored";
    private const long FileMinimum = 20L * 1048576, TemporaryMinimum = 10L * 1048576;
    // Archivos que indican un proyecto o programa: mover algo de su carpeta podría romperlo.
    private static readonly HashSet<string> ProjectSigns = new(StringComparer.OrdinalIgnoreCase)
    { ".exe", ".dll", ".sln", ".csproj", ".vcxproj", ".prproj", ".aep", ".drp", ".kdenlive", ".veg", ".blend", ".uproject", ".unity", ".flp", ".als", ".vbox", ".vmx" };
    private static readonly string[] ProjectNames = [".git", "package.json", "node_modules", "pom.xml", "Cargo.toml", "pyproject.toml"];

    internal static string[] Ignored(LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Read<string[]>(IgnoredKey) ?? [];
    internal static void Ignore(IEnumerable<string> keys, LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Write(IgnoredKey,
        keys.Concat(Ignored(db)).Distinct(StringComparer.OrdinalIgnoreCase).Take(1000).ToArray());
    internal static string[] KeysToIgnore(OneClickItem item) => item.Kind switch
    {
        OneClickKind.Files => item.Paths!.Select(p => "archivo:" + p).ToArray(),
        OneClickKind.Temporaries or OneClickKind.Bin or OneClickKind.Game or OneClickKind.App or OneClickKind.Clean => [],
        _ => [item.Key]
    };
    internal static OneClickUndo? LastUndo(LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Read<OneClickUndo>(UndoKey) is { Empty: false } undo ? undo : null;
    private static void SaveUndo(OneClickUndo undo, LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Write(UndoKey, undo);

    internal static bool InsideProject(string path, string root, Dictionary<string, bool>? known = null)
    {
        known ??= new(StringComparer.OrdinalIgnoreCase);
        for (var folder = Path.GetDirectoryName(path); folder is not null && folder.Length > root.Length; folder = Path.GetDirectoryName(folder))
        {
            if (!known.TryGetValue(folder, out var project))
            {
                try
                {
                    project = ProjectNames.Any(n => Path.Exists(Path.Combine(folder, n))) ||
                        Directory.EnumerateFiles(folder).Take(2000).Any(f => ProjectSigns.Contains(Path.GetExtension(f)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { project = true; }
                known[folder] = project;
            }
            if (project)
                return true;
        }
        return false;
    }
    internal static string[] SafeFiles(IEnumerable<string> paths)
    {
        var roots = AuditService.WatchRoots(CancellationToken.None);
        var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        return paths.Where(p => roots.FirstOrDefault(r => p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) is { } root &&
            MigrationService.Eligible(p) && !InsideProject(p, root, known)).ToArray();
    }
    internal static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        <= 4 => string.Join(", ", names.Take(names.Count - 1)) + " y " + names[^1],
        _ => string.Join(", ", names.Take(3)) + $" y {names.Count - 3} más"
    };
    private static string ProgramName(OneClickItem item) => item.Program?.Name ?? StartupReview.KnownName(item.Startup!) ?? item.Startup!.Name;
    internal static OneClickProblem[] Problems(IReadOnlyList<OneClickItem> items)
    {
        var found = new List<OneClickProblem>();
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Files))
            found.Add(new(item.Suggested ? "El disco C tiene poco espacio libre" : "Puedes tener más espacio en C", $"{item.Title}. {item.Detail}.", item.Suggested, [item]));
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Hibernation))
            found.Add(new(item.Title, item.Detail, item.Suggested, [item]));
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Startup && !i.Suggested))
            found.Add(new($"{ProgramName(item)} se abre solo al encender", item.Detail, false, [item]));
        var startup = items.Where(i => i.Kind == OneClickKind.Startup && i.Suggested).ToArray();
        if (startup.Length > 0)
            found.Add(startup.Length == 1
                ? new($"{ProgramName(startup[0])} se abre solo al encender", "Hace más lento el encendido. Haré que no se abra solo; tú podrás abrirlo cuando quieras.", true, startup)
                : new($"{startup.Length} programas se abren solos al encender", $"{Names(startup.Select(ProgramName).ToArray())}. Hacen más lento el encendido. Haré que no se abran solos; tú podrás abrirlos cuando quieras.", true, startup));
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Energy))
            found.Add(item.Key == OptimizationCategories.Energy
                ? new("Tu PC no está usando toda su fuerza", "Windows la está ahorrando. Le daré más con el cargador puesto; con batería no cambia nada.", item.Suggested, [item])
                : new("El procesador tiene un límite puesto", "Está puesto en Windows. Lo quitaré: va más rápido, pero puede calentar más.", item.Suggested, [item]));
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Temporaries))
            found.Add(new("Hay basura vieja guardada", $"Borraré hasta {SizeText(item.Bytes)} de temporales sin usar desde hace más de dos semanas. No se puede deshacer.", item.Suggested, [item]));
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Bin))
            found.Add(new($"La papelera ocupa {SizeText(item.Bytes)}", "Opcional: la vaciaré solo si la marcas. No se podrá recuperar.", item.Suggested, [item]));
        // Jugando, primero el juego y el programa que más memoria le quita.
        foreach (var item in items.Where(i => i.Kind is OneClickKind.Game or OneClickKind.App or OneClickKind.Tweak or OneClickKind.Clean))
            found.Add(new(item.Title, item.Detail, item.Suggested, [item]));
        return found.OrderBy(p => p.Items[0].Kind switch
        {
            OneClickKind.Game => 0,
            OneClickKind.Tweak when p.Items[0].Key.StartsWith(TweakKey + GameTweaks.Gpu, StringComparison.Ordinal) => 1,
            OneClickKind.App => 2,
            OneClickKind.Tweak => 3,
            _ => p.Suggested ? 4 : 5
        }).ToArray();
    }
    internal static string SizeText(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824d:N1} GB" : bytes >= 1048576 ? $"{bytes / 1048576d:N0} MB" : "menos de 1 MB";

    // Disco elegido por el usuario. Si nunca eligió y solo hay uno válido, se propone ese; se guarda al aceptar.
    internal static VolumeInfo FindTarget()
    {
        var preference = PreferenceStore.Load();
        var volumes = VolumeService.Read().Where(v => v.Eligible && v.Format == "NTFS").ToArray();
        if (preference is null)
            return volumes.Length switch
            {
                1 => volumes[0],
                0 => throw new IOException("No hay otro disco con 10 GB libres al que mover archivos."),
                _ => throw new IOException("Elige en Ajustes a qué disco quieres mover los archivos.")
            };
        // Preferencia guardada por una versión anterior, sin la identidad completa del disco.
        if (preference.VolumeGuid is null && volumes.FirstOrDefault(v => VolumeService.Matches(v, preference)) is { } same)
            return same;
        return PreferredPaths.Target();
    }
    private static void SaveTarget(VolumeInfo target)
    {
        if (PreferenceStore.Load() is not { VolumeGuid: not null })
            PreferenceStore.Save(new(target.Root, target.Serial!, MigrationNative.VolumeId(target.Root)));
    }
    // Propone solo lo necesario para llegar a la meta, empezando por lo más grande.
    internal static OneClickItem? FindFiles(long missing, CancellationToken token, int maxSeconds, Func<bool>? shouldYield, IReadOnlySet<string> ignored)
    {
        var target = FindTarget();
        var audit = AuditService.Scan(token, null, maxSeconds, shouldYield);
        var candidates = audit.Largest.Where(f => f.Bytes >= FileMinimum && !ignored.Contains("archivo:" + f.Path)).ToArray();
        var safe = SafeFiles(candidates.Select(f => f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = new List<AuditItem>();
        long total = 0;
        foreach (var file in candidates.Where(f => safe.Contains(f.Path)))
        {
            if (total >= missing || target.FreeBytes < total + file.Bytes + 10L * 1073741824)
                break;
            files.Add(file);
            total += file.Bytes;
        }
        if (files.Count == 0)
            return null;
        return new("archivos", OneClickKind.Files, files.Count == 1 ? $"Mover un archivo grande a {target.Root[..1]}" : $"Mover {files.Count} archivos grandes a {target.Root[..1]}",
            $"{SizeText(total)}: " + string.Join(", ", files.Take(3).Select(f => Path.GetFileName(f.Path))) + (files.Count > 3 ? $" y {files.Count - 3} más" : ""),
            true, total, files.Select(f => f.Path).ToArray(), Target: target);
    }
    // Cada paso queda a la vista el tiempo justo para leerlo.
    private static void Pause(System.Diagnostics.Stopwatch watch, int pace, CancellationToken token)
    {
        var left = pace - (int)watch.ElapsedMilliseconds;
        if (left > 0)
            token.WaitHandle.WaitOne(left);
    }
    // Solo lectura. Cada parte es independiente: si una falla, se dice y las demás continúan.
    internal static OneClickReview Review(CancellationToken token, int maxSeconds = 15, Func<bool>? shouldYield = null, IProgress<OneClickStep>? progress = null, int pace = 0,
        PlayingNow? playing = null)
    {
        var items = new List<OneClickItem>();
        var lines = new List<ReviewLine>();
        double? braked = null;
        Diagnosis? cause = null;
        int step = 0, total = playing is { Game: true } ? 8 : 7;
        bool manual = false;
        void Part(string area, string doing, string? page, Func<(OneClickItem[] Found, string Text)> read)
        {
            token.ThrowIfCancellationRequested();
            var index = step++;
            progress?.Report(new(index, total, doing + "…", StepState.Running));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                manual = false;
                var (found, text) = read();
                items.AddRange(found);
                lines.Add(new(area, text, found.Any(i => i.Suggested) ? ReviewState.Improve : manual ? ReviewState.Manual : ReviewState.Good, page));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Trace.WriteLine($"Optimizar, {area}: {ex}");
                lines.Add(new(area, "No se pudo revisar: " + ex.Message, ReviewState.Unknown, page));
            }
            Pause(watch, pace, token);
            token.ThrowIfCancellationRequested();
            progress?.Report(new(index, total, $"{area}: {lines[^1].Text}", lines[^1].State == ReviewState.Good ? StepState.Done : StepState.Attention));
        }
        var ignored = Ignored().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (playing is { Game: true })
        {
            Part("Tu juego", $"Viendo si {playing.Name} tiene prioridad", "juegos", () =>
            {
                var check = GameBoostRuntime.Default.Check();
                manual = check is GameBoostCheck.NoPower or GameBoostCheck.Blocked;
                return check == GameBoostCheck.CanRaise
                    ? ([new("juego", OneClickKind.Game, $"{playing.Name} no tiene toda la energía",
                        "Se la daré ahora y cada vez que juegues. Al cerrar el juego, vuelve a como estaba. No toco el juego.", true)], $"Se le puede dar más energía a {playing.Name}.")
                    : ([], check switch
                    {
                        GameBoostCheck.NoPower => "Conecta el cargador para darle más energía.",
                        GameBoostCheck.Blocked => "Hay otro ajuste de energía puesto. No lo cambio.",
                        _ => $"{playing.Name} ya tiene toda la energía."
                    });
            });
            Part("Tu gráfica", "Viendo qué gráfica usa y si se calienta", "juegos", () =>
            {
                var heat = GameGraphics.Heat(token);
                if (GameGraphics.RunningGame() is not { } running)
                    return ([], "El juego se cerró.");
                var (two, use) = GameGraphics.Read(running.Id, token);
                var path = two ? ProcessTable.PathOf(running.Id) : null;
                var found = new List<OneClickItem>();
                if (path is not null && use != GraphicsUse.Fast && !GameTweaks.Default.UsesFastGpu(path) && !ignored.Contains(TweakKey + GameTweaks.Gpu + path))
                    found.Add(new(TweakKey + GameTweaks.Gpu + path, OneClickKind.Tweak,
                        use == GraphicsUse.Slow ? $"{playing.Name} usa la gráfica lenta" : $"Windows podría darle la gráfica lenta a {playing.Name}",
                        "Le diré a Windows que use siempre tu NVIDIA. Se nota la próxima vez que abras el juego.", true, Paths: [path]));
                manual = heat is { Slowed: true } || use == GraphicsUse.Slow;
                var text = use == GraphicsUse.Fast ? $"{playing.Name} usa tu NVIDIA. " : use == GraphicsUse.Slow ? $"{playing.Name} usa la gráfica lenta. " : "";
                text += heat is null ? "" : heat.Slowed ? $"Va frenada por calor ({heat.Celsius:N0} °C): levanta la laptop por detrás y destapa las rejillas." : $"Está a {heat.Celsius:N0} °C, sin frenarse.";
                return (found.ToArray(), text.Length > 0 ? text.Trim() : "No pude ver los datos de tu gráfica.");
            });
        }
        else
            Part("Energía", "Revisando la energía", null, () =>
        {
            var engine = OptimizationRuntime.Default;
            var checks = engine.Plan();
            var found = Energy(engine).Where(i => !ignored.Contains(i.Key)).ToArray();
            return (found, found.Length > 0 ? "Se puede mejorar." : checks.FirstOrDefault(c => c.State == CheckState.Deferred) is { } wait ? wait.Reason :
                checks.Any(c => c.State == CheckState.Correct) ? "Ya está al máximo." : "Windows no ofrece ajustes en este PC.");
        });
        Part("Procesador", "Comprobando la velocidad del procesador", "procesador", () =>
        {
            if (CpuTest.Measure(token) is { Braked: true } slow)
            {
                braked = slow.Gigahertz;
                cause = BrakeCause.Now(slow.Gigahertz, token);
                manual = true;
                return ([], $"Está frenado: va a {slow.Gigahertz:N1} GHz.");
            }
            if (WindowsPowerPlatform.Instance.OnAcPower() != false)
                BrakeCause.Fixed();
            // Lo que se vio jugando ayuda a saber si de verdad quedó arreglado.
            manual = MatchRuntime.Last() is { BrakedAt: not null } match && DateTimeOffset.Now - match.Ended < TimeSpan.FromDays(1);
            return ([], manual ? "Ahora va bien, pero en tu última partida se frenó. Juega otra vez y te digo si se arregló." : "Trabaja a buena velocidad.");
        });
        Part("Programas abiertos", "Midiendo qué programas gastan más", null, () =>
        {
            using var speed = new DiskActivityProbe();
            var uses = ProcessTable.Measure(token);
            var read = speed.Read();
            double? rate = read.TryGetValue("CPU performance", out var value) ? value : null;
            var load = uses.Sum(u => u.Percent);
            var slowed = braked is null && Slowed(rate, load);
            var games = GameList.Names();
            uses = uses.Where(u => u.Percent >= 3 && u.Name != "ConfigMiPC" && !games.Contains(u.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
            // Con npm start la app vive dentro del terminal de VS Code: cerrarlo la cerraría también.
            var apps = GamingApplications.Closable().Where(a => !(BuildChannel.IsDevelopment && a.Process == "Code"))
                .Select(a => (App: a, Cpu: uses.FirstOrDefault(u => string.Equals(u.Name, a.Process, StringComparison.OrdinalIgnoreCase))?.Percent ?? 0))
                .Where(a => a.Cpu >= 8 || playing is not null && a.App.MemoryMB >= 500).OrderByDescending(a => a.Cpu >= 8 ? a.Cpu : 0).ThenByDescending(a => a.App.MemoryMB).ToArray();
            // Cerrar un programa lo decide siempre el usuario.
            OneClickItem[] found = apps.Length == 0 ? [] : [new("programa:" + apps[0].App.Process, OneClickKind.App,
                apps[0].Cpu >= 8 ? $"{apps[0].App.Name} usa el {apps[0].Cpu:N0} % del procesador" : $"{apps[0].App.Name} usa {SizeText(apps[0].App.MemoryMB * 1048576)} de memoria",
                "Opcional: márcalo y lo cierro, como si pulsaras la X. Si tienes algo sin guardar, te preguntará.", false)];
            // Navegadores que siguen trabajando sin ninguna ventana.
            found = [.. found, .. BackgroundApps.Hidden().Select(p => new OneClickItem(TweakKey + BackgroundApps.Id + p, OneClickKind.Tweak, $"{BackgroundApps.Name(p)} sigue trabajando aunque lo cierres",
                $"Haré que se apague del todo al cerrarlo. {BackgroundApps.Name(p)} mostrará «Administrado por tu organización»: es normal. Windows te pedirá permiso.", true)).Where(i => !ignored.Contains(i.Key))];
            manual = slowed || uses.Any(u => u.Percent >= 10);
            return (found, UseText(uses) + (slowed ? " El procesador va por debajo de su velocidad normal. Suele ser calor: levanta la laptop por detrás." : ""));
        });
        Part("Ajustes para jugar", "Revisando los ajustes de Windows para jugar", null, () =>
        {
            var found = new List<OneClickItem>();
            if (GameTweaks.Default.RecordsAlways)
                found.Add(new(TweakKey + GameTweaks.Recording, OneClickKind.Tweak, "Windows graba tus juegos todo el tiempo",
                    "Apagaré esa grabación automática, que gasta fuerza. Podrás seguir grabando cuando tú quieras.", true));
            if (GameTweaks.Default.ModeOff)
                found.Add(new(TweakKey + GameTweaks.Mode, OneClickKind.Tweak, "El Modo Juego de Windows está apagado", "Lo encenderé para que Windows le dé prioridad al juego.", true));
            found.RemoveAll(i => ignored.Contains(i.Key));
            return (found.ToArray(), found.Count > 0 ? "Se pueden mejorar." : "Están bien.");
        });
        Part("Encendido", "Revisando qué programas se abren solos", "programas", () =>
        {
            var all = StartupPrograms.Read();
            var entries = StartupReview.Optional().Select(o => o.Entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var found = all.Where(p => p.Advice == StartupAdvice.Remove ? p.Entry is null || entries.Contains(p.Entry.Name) : p.Offer)
                .Select(p => new OneClickItem("inicio:" + (p.Entry?.Name ?? p.Id), OneClickKind.Startup, p.Name + ": no abrir al encender el PC",
                    (p.Advice == StartupAdvice.Remove ? "Podrás abrirlo tú cuando quieras." : p.Why) + (p.Admin ? " Windows te pedirá permiso." : ""),
                    p.Advice == StartupAdvice.Remove, Startup: p.Entry, Program: p)).Where(i => !ignored.Contains(i.Key)).ToArray();
            var extra = found.Count(i => i.Suggested);
            return (found, all.Length == 0 ? "Ningún programa se abre solo." : (all.Length == 1 ? "1 programa se abre solo" : $"{all.Length} programas se abren solos") +
                (extra == 0 ? "." : extra == 1 ? " y 1 no hace falta." : $" y {extra} no hacen falta."));
        });
        Part("Basura", "Buscando archivos basura", null, () =>
        {
            var found = new List<OneClickItem>();
            var old = OldTemporaries.Find(token, playing is null ? 10 : 4);
            if (old.Bytes >= TemporaryMinimum)
                found.Add(new("temporales", OneClickKind.Temporaries, "Borrar temporales viejos", $"Hasta {SizeText(old.Bytes)} sin usar desde hace más de dos semanas.", true, old.Bytes));
            var root = Path.GetPathRoot(Environment.SystemDirectory)!;
            var bin = RecycleBin.Read(root);
            // Vaciarla no se puede deshacer: el usuario decide marcarla.
            if (bin.Bytes >= TemporaryMinimum)
                found.Add(new("papelera", OneClickKind.Bin, "Vaciar la papelera", $"{SizeText(bin.Bytes)}. No se podrá recuperar.", false, bin.Bytes));
            return (found.ToArray(), found.Count > 0 ? $"Se pueden liberar {SizeText(found.Sum(f => f.Bytes))}." : "Casi no hay nada que limpiar.");
        });
        Part("Disco C", "Revisando el espacio del disco C", "espacio", () =>
        {
            var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("no se encontró el disco de Windows.");
            var missing = SystemDiskAnalyzer.GoalShortfall(system.FreeBytes, system.TotalBytes);
            var tight = Tight(system.FreeBytes, system.TotalBytes);
            var free = $"Tiene {SizeText(system.FreeBytes)} libres. ";
            // Limpiar o mover carga el disco: puede esperar.
            if (playing is not null)
            {
                manual = tight;
                return ([], free + (tight ? "Es poco: lo vemos cuando termines." : "Está bien."));
            }
            VolumeInfo? target = null;
            try
            {
                target = FindTarget();
            }
            catch (IOException) when (!tight) { }
            // Nada se manda a un disco con errores.
            int own = DiskHealth.Errors(system.Root, token), other = target is null ? 0 : DiskHealth.Errors(target.Root, token);
            var warning = (own > 0 ? $" Windows registró {own} errores de lectura en C este mes: guarda copia de lo importante." : "") +
                (other > 0 ? $" En {target!.Root[..1]} registró {other}: no moveré nada allí." : own > 0 && target is not null ? $" En {target.Root[..1]} no hay ninguno." : "") +
                (DiskHealth.CareOff() ? " El mantenimiento automático del SSD está apagado: actívalo en «Desfragmentar y optimizar unidades» de Windows." : "");
            var found = new List<OneClickItem>();
            // Una carpeta que mandaste al otro disco y algo devolvió a C.
            if (target is not null && other == 0)
                foreach (var moved in DestinationVerification.Read().Where(d => d.Alert && d.Id.StartsWith("folder:", StringComparison.Ordinal) && d.Actual.StartsWith(system.Root, StringComparison.OrdinalIgnoreCase)))
                    if (!ignored.Contains(TweakKey + FolderKey + d(moved)))
                        found.Add(new(TweakKey + FolderKey + d(moved), OneClickKind.Tweak, $"{moved.Name} volvió a guardarse en C", $"Lo nuevo irá otra vez a {target.Root[..1]}. Lo que ya está en C no se mueve ni se borra.", true));
            static string d(DestinationCheck check) => check.Id["folder:".Length..];
            var hibernation = missing > 0 && !ignored.Contains("hibernacion") && Hibernation.Enabled() ? Hibernation.Bytes() : 0;
            if (hibernation >= Hibernation.Minimum)
            {
                found.Add(new("hibernacion", OneClickKind.Hibernation, $"La hibernación ocupa {SizeText(hibernation)} en C",
                    "Si solo usas Apagar y Suspender, no te hace falta. El PC puede encender algo más lento. Windows te pedirá permiso y se puede deshacer.", true, hibernation));
                missing -= hibernation;
            }
            if (missing > 0 && target is not null && other == 0 && FindFiles(missing, token, maxSeconds, shouldYield, ignored) is { } file)
                found.Add(file with { Suggested = tight });
            manual = warning.Length > 0 || tight && found.Count == 0;
            return (found.ToArray(), free + (found.Sum(f => f.Bytes) > 0 ? $"Puedes liberar {SizeText(found.Sum(f => f.Bytes))} más." : tight ? "Es poco, pero no encontré archivos grandes que mover." : "Está bien.") + warning);
        });
        return new(items.ToArray(), lines.ToArray(), playing, braked, cause);
    }
    // Espacio: mide C y junta todo lo que se puede liberar. No borra ni mueve nada.
    internal static SpaceReport Space(CancellationToken token, IProgress<OneClickStep>? progress = null, int pace = 0, int maxSeconds = 900)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var items = new List<OneClickItem>();
        var lines = new List<ReviewLine>();
        var shown = Array.Empty<SpaceShown>();
        SystemDiskAnalysis? analysis = null;
        int step = 0;
        void Part(string area, string doing, Func<Action<string>, string> read)
        {
            var index = step++;
            void Say(string text) => progress?.Report(new(index, 4, text + "…", StepState.Running));
            Say(doing);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var state = ReviewState.Good;
            string text;
            try
            {
                text = read(Say);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                state = ReviewState.Unknown;
                text = "No se pudo revisar: " + ex.Message;
            }
            Pause(watch, pace, token);
            token.ThrowIfCancellationRequested();
            lines.Add(new(area, text, state));
            progress?.Report(new(index, 4, $"{area}: {text}", state == ReviewState.Good ? StepState.Done : StepState.Attention));
        }
        Part("Disco C", "Midiendo el disco C", say =>
        {
            long last = 0;
            analysis = SystemDiskAnalyzer.Analyze(token, new Relay<string>(text =>
            {
                if (Environment.TickCount64 - last < 700)
                    return;
                last = Environment.TickCount64;
                say("Midiendo el disco C: " + text.Split(" · ")[^1]);
            }), () => clock.Elapsed.TotalSeconds > maxSeconds || GamingSession.KnownGameOrRecordingRunning());
            shown = SpaceCleaner.Received(analysis);
            if (Hibernation.Enabled() && Hibernation.Bytes() is >= Hibernation.Minimum and var bytes)
                items.Add(new("hibernacion", OneClickKind.Hibernation, $"La hibernación ocupa {SizeText(bytes)} en C",
                    "Si solo usas Apagar y Suspender, no te hace falta. El PC puede encender algo más lento. Windows te pedirá permiso y se puede deshacer.", true, bytes));
            return $"{SizeText(analysis.FreeBytes)} libres de {SizeText(analysis.TotalBytes)}." + (analysis.Partial ? " Se detuvo antes de terminar." : "");
        });
        Part("Basura", "Buscando basura vieja", _ =>
        {
            var old = OldTemporaries.Find(token);
            if (old.Bytes >= TemporaryMinimum)
                items.Add(new("temporales", OneClickKind.Temporaries, "", "", true, old.Bytes));
            var bin = RecycleBin.Read(Path.GetPathRoot(Environment.SystemDirectory)!);
            if (bin.Bytes >= TemporaryMinimum)
                items.Add(new("papelera", OneClickKind.Bin, "", "", false, bin.Bytes));
            return old.Bytes + bin.Bytes >= TemporaryMinimum ? $"{SizeText(old.Bytes + bin.Bytes)}." : "Casi nada.";
        });
        Part("Sobras de programas", "Buscando instaladores y cachés", _ =>
        {
            var found = SpaceCleaner.Find(token);
            items.AddRange(found);
            return found.Length == 0 ? "Casi nada." : $"{SizeText(found.Sum(f => f.Bytes))}.";
        });
        Part("Archivos grandes", "Buscando archivos tuyos grandes", _ =>
        {
            var large = (analysis?.LargestFiles ?? []).Where(f => f.Bytes >= FileMinimum).ToArray();
            var safe = SafeFiles(large.Select(f => f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            large = large.Where(f => safe.Contains(f.Path)).ToArray();
            if (large.Length == 0)
                return "No hay ninguno que mover.";
            var target = FindTarget();
            if (DiskHealth.Errors(target.Root, token) is > 0 and var errors)
                return $"Hay {large.Length}, pero Windows registró {errors} errores en {target.Root[..1]} este mes: no moveré nada allí.";
            var fits = new List<DiskSize>();
            foreach (var file in large)
                if (target.FreeBytes > fits.Sum(f => f.Bytes) + file.Bytes + 10L * 1073741824)
                    fits.Add(file);
            if (fits.Count == 0)
                return $"No caben en {target.Root[..1]}.";
            items.Add(new("archivos", OneClickKind.Files, fits.Count == 1 ? $"Mover un archivo grande a {target.Root[..1]}" : $"Mover {fits.Count} archivos grandes a {target.Root[..1]}",
                $"{SizeText(fits.Sum(f => f.Bytes))}: " + Names(fits.Select(f => f.Name).ToArray()), false, fits.Sum(f => f.Bytes), fits.Select(f => f.Path).ToArray(), Target: target));
            return $"{SizeText(fits.Sum(f => f.Bytes))} se pueden mover a {target.Root[..1]}.";
        });
        return new(items.ToArray(), lines.ToArray(), shown);
    }
    // Por debajo de su velocidad normal mientras trabaja de verdad: algo lo está frenando.
    internal static bool Slowed(double? rate, double load) => rate is > 5 and < 85 && load >= 50;
    // Clavado muy por debajo de lo normal mientras trabaja: no es calor pasajero, es un freno de seguridad de la laptop.
    internal static bool Braked(double? rate, double gigahertz) => rate is > 5 and < 50 && gigahertz is > 0 and < 1.3;
    // Por debajo de una cuarta parte libre sí conviene actuar; por encima es opcional.
    internal static bool Tight(long free, long total) => total > 0 && free < total / 4;
    internal static string UseText(IReadOnlyList<ProcessUse> uses)
    {
        if (uses.Count == 0)
            return "Ninguno gasta de más.";
        var top = uses.GroupBy(u => GamingApplications.Friendly(u.Name)).Select(g => (Name: g.Key, Percent: g.Sum(u => u.Percent), Process: g.First().Name))
            .OrderByDescending(u => u.Percent).Take(2).ToArray();
        return "Lo que más procesador usa: " + Names(top.Select(u => $"{u.Name} ({u.Percent:N0} %)").ToArray()) + "." +
            (top[0].Percent < 10 || GamingApplications.AntiCheat(top[0].Process) ? "" :
                GamingApplications.FromWindows(top[0].Process) ? " Es de Windows y suele bajar solo." :
                !GamingApplications.Known(top[0].Process) ? " No lo conozco: si no sabes qué es, déjalo." : $" Cierra {top[0].Name} si no lo necesitas.");
    }
    internal static OneClickItem[] Energy(OptimizationEngine engine)
    {
        var policy = engine.Policy();
        return engine.Plan().Where(c => c.State is CheckState.Fix or CheckState.NeedsPermission).Select(c => c.Category).Distinct().Select(category =>
            category == OptimizationCategories.Energy
                ? new OneClickItem(category, OneClickKind.Energy, "Dar más fuerza con el cargador puesto", "Responde más rápido. Con batería no cambia nada.", true)
                // Este límite a veces se pone a propósito para evitar calor: no se marca por el usuario.
                : new OneClickItem(category, OneClickKind.Energy, "Quitar un límite del procesador", "Va más rápido, pero puede calentar más.", policy.Allows(category)))
            .ToArray();
    }

    internal static OneClickResult Apply(IReadOnlyList<OneClickItem> items, CancellationToken token, IProgress<OneClickStep>? progress = null, int pace = 0, bool check = false)
    {
        var done = new List<string>();
        var pending = new List<string>();
        var settings = new List<Guid>();
        var startup = new List<string>();
        var files = new List<Guid>();
        bool cancelled = false, game = false, hibernation = false;
        var before = FreeSpace();
        var tweaks = new List<string>();
        void Remember()
        {
            var undo = new OneClickUndo(DateTimeOffset.Now, settings.ToArray(), startup.ToArray(), files.ToArray(), game, tweaks.ToArray(), hibernation);
            if (!undo.Empty)
                SaveUndo(undo);
        }
        int step = 0, total = items.Select(i => i.Kind == OneClickKind.Clean ? i.Key : i.Kind.ToString()).Distinct().Count() + (check ? 1 : 0);
        // El paso muestra qué hace en cada momento y termina con lo que consiguió o con el motivo de no poder.
        void Part(string stage, string failure, Action<Action<string>> run)
        {
            if (cancelled)
                return;
            var index = step++;
            int doneBefore = done.Count, pendingBefore = pending.Count;
            void Say(string text) => progress?.Report(new(index, total, text + "…", StepState.Running));
            Say(stage);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                token.ThrowIfCancellationRequested();
                run(Say);
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception ex) { pending.Add(failure + ": " + ex.Message); }
            finally { Remember(); }
            Pause(watch, pace, token);
            var good = done.Skip(doneBefore).ToArray();
            var bad = pending.Skip(pendingBefore).ToArray();
            var text = string.Join(" ", good);
            if (bad.Length > 0)
                text = (text + " No se pudo: " + bad[0] + (bad.Length > 1 ? $" (y {bad.Length - 1} más)" : "")).Trim();
            if (cancelled)
                text = (text + " Se detuvo aquí.").Trim();
            progress?.Report(new(index, total, text.Length > 0 ? text : "Sin cambios.", bad.Length > 0 || cancelled ? StepState.Attention : StepState.Done,
                bad.Length > 1 ? string.Join("\n", bad.Take(30)) : null));
        }
        if (items.Any(i => i.Kind == OneClickKind.Game))
            Part("Dándole toda la energía a tu juego", "Juego", _ =>
            {
                game = true;
                if (!GameBoostRuntime.RaiseNow())
                    throw new IOException("Windows no dejó subir la energía. Lo intentaré cada vez que juegues.");
                done.Add("Tu juego ya tiene toda la energía.");
            });
        foreach (var item in items.Where(i => i.Kind == OneClickKind.App))
            Part("Cerrando " + GamingApplications.Friendly(item.Key["programa:".Length..]), "Programa", _ =>
            {
                var process = item.Key["programa:".Length..];
                var name = GamingApplications.Closable().FirstOrDefault(a => a.Process == process).Name;
                var busy = PerformanceService.MemoryLoad();
                if (name is not null)
                {
                    GamingApplications.AskToClose(process);
                    var wait = System.Diagnostics.Stopwatch.StartNew();
                    while (GamingApplications.Closable().Any(a => a.Process == process))
                    {
                        if (wait.Elapsed > TimeSpan.FromSeconds(8))
                            throw new IOException($"{name} sigue abierto. Mira si te pregunta algo antes de cerrarse.");
                        token.WaitHandle.WaitOne(400);
                        token.ThrowIfCancellationRequested();
                    }
                }
                // Se mide de verdad: antes y después de cerrarlo.
                token.WaitHandle.WaitOne(name is null ? 0 : 1000);
                var now = PerformanceService.MemoryLoad();
                done.Add($"{name ?? "El programa"} está cerrado." + (busy is uint old && now < old ? $" Memoria usada: {old} % → {now} %." : ""));
            });
        var changes = items.Where(i => i.Kind == OneClickKind.Tweak).Select(i => i.Key[TweakKey.Length..]).ToArray();
        if (changes.Length > 0)
            Part("Ajustando Windows", "Ajustes", say =>
            {
                foreach (var id in changes)
                {
                    token.ThrowIfCancellationRequested();
                    var gpu = id.StartsWith(GameTweaks.Gpu, StringComparison.Ordinal);
                    say(id.StartsWith(BackgroundApps.Id, StringComparison.Ordinal) ? "Apagando el trabajo en segundo plano. Acepta el permiso de Windows" :
                        id.StartsWith(FolderKey, StringComparison.Ordinal) ? "Devolviendo la carpeta a su disco" : gpu ? "Eligiendo la gráfica potente" : id == GameTweaks.Recording ? "Apagando la grabación automática" : "Encendiendo el Modo Juego de Windows");
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    // Se anota antes: si algo falla a medias, también se puede deshacer.
                    tweaks.Add(id);
                    Remember();
                    try
                    {
                        if (id.StartsWith(BackgroundApps.Id, StringComparison.Ordinal))
                        {
                            BackgroundApps.Set(id[BackgroundApps.Id.Length..], true);
                            done.Add($"{BackgroundApps.Name(id[BackgroundApps.Id.Length..])} se apagará del todo al cerrarlo, desde el próximo reinicio.");
                            continue;
                        }
                        if (id.StartsWith(FolderKey, StringComparison.Ordinal))
                        {
                            var name = id[FolderKey.Length..];
                            DownloadService.RedirectKeepingFiles(DownloadService.Current(name), DownloadService.Destination(name), name);
                            done.Add($"{DownloadService.Route(name).Label} vuelve a guardarse en {DownloadService.Destination(name)[..1]}.");
                            continue;
                        }
                        GameTweaks.Default.Apply(id);
                        done.Add(gpu ? $"{GameList.Display(Path.GetFileNameWithoutExtension(id))} usará tu NVIDIA la próxima vez que lo abras." :
                            id == GameTweaks.Recording ? "Windows ya no graba solo." : "Modo Juego de Windows encendido.");
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        pending.Add("Ajustes: " + ex.Message);
                        if (id.StartsWith(BackgroundApps.Id, StringComparison.Ordinal) || id.StartsWith(FolderKey, StringComparison.Ordinal))
                            tweaks.Remove(id);
                    }
                    Pause(watch, pace / 2, token);
                }
            });
        var categories = items.Where(i => i.Kind == OneClickKind.Energy).Select(i => i.Key).ToArray();
        if (categories.Length > 0)
            Part("Midiendo la velocidad de ahora", "Energía", say =>
            {
                var engine = OptimizationRuntime.Default;
                var before = SpeedProbe.Measure(token);
                say("Dando más fuerza al procesador");
                var policy = engine.Policy();
                engine.SavePolicy(policy.Categories.Concat(categories).Distinct().ToArray(), policy.Automatic);
                var run = engine.Apply("Manual", token, categories);
                var ok = run.Changes.Where(c => c.Status == ChangeStatus.Verified).ToArray();
                settings.AddRange(ok.Select(c => c.Id));
                Remember();
                if (ok.Length == 0)
                {
                    pending.Add("Energía: " + run.Message);
                    return;
                }
                say("Comprobando que de verdad mejoró");
                Thread.Sleep(1500);
                var change = SpeedProbe.Change(before, SpeedProbe.Measure(token));
                if (change < 0)
                {
                    // Se repite para no decidir por un pico aislado; si de verdad empeora, se deja como estaba.
                    Thread.Sleep(1500);
                    change = SpeedProbe.Change(before, SpeedProbe.Measure(token));
                    if (change < 0)
                    {
                        foreach (var c in ok.Reverse())
                            if (engine.Restore(c.Id).Status == ChangeStatus.Restored)
                                settings.Remove(c.Id);
                        done.Add("La energía no mejoró: se dejó como estaba.");
                        return;
                    }
                }
                done.Add(change > 0 ? $"El procesador responde un {change} % más rápido." : "Energía ajustada. La velocidad máxima sigue igual.");
            });
        if (items.FirstOrDefault(i => i.Kind == OneClickKind.Hibernation) is { } sleep)
            Part("Quitando la hibernación. Acepta el permiso de Windows", "Hibernación", _ =>
            {
                Hibernation.Set(false);
                hibernation = true;
                done.Add($"Hibernación quitada: {SizeText(sleep.Bytes)}.");
            });
        var programs = items.Where(i => i.Kind == OneClickKind.Startup).ToArray();
        if (programs.Length > 0)
            Part("Aligerando el encendido", "Encendido", say =>
            {
                var names = new List<string>();
                try
                {
                    foreach (var item in programs)
                    {
                        token.ThrowIfCancellationRequested();
                        say($"Quitando {ProgramName(item)} del encendido" + (item.Program?.Admin == true ? ". Acepta el permiso de Windows" : ""));
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        try
                        {
                            if (item.Startup is not null)
                                StartupReview.Disable(item.Startup);
                            else
                                StartupPrograms.Disable(item.Program!);
                            startup.Add(item.Startup?.Name ?? Mark + item.Program!.Id);
                            names.Add(ProgramName(item));
                            Remember();
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException) { pending.Add(ProgramName(item) + ": " + ex.Message); }
                        Pause(watch, pace / 2, token);
                    }
                }
                finally
                {
                    if (names.Count > 0)
                        done.Add(names.Count == 1 ? $"{names[0]} ya no se abrirá solo." : $"{Names(names)} ya no se abrirán solos.");
                }
            });
        if (items.Any(i => i.Kind == OneClickKind.Temporaries))
            Part("Borrando la basura vieja", "Temporales", _ =>
            {
                var result = SafetyGate.Confirmed(() => CleanupService.Exclusive(() => OldTemporaries.Remove(token)));
                done.Add($"Basura borrada: {SizeText(result.Bytes)}." + (result.Kept > 0 ? " Lo que está en uso se conservó." : ""));
            });
        if (items.FirstOrDefault(i => i.Kind == OneClickKind.Bin) is { } bin)
            Part("Vaciando la papelera", "Papelera", _ =>
            {
                var root = Path.GetPathRoot(Environment.SystemDirectory)!;
                RecycleBin.EmptyFromWorker(root);
                if (RecycleBin.Read(root).Items > 0)
                    throw new IOException("quedaron elementos dentro.");
                done.Add($"Papelera vacía: {SizeText(bin.Bytes)}.");
            });
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Clean))
            Part("Limpiando: " + item.Title.Split(':')[0].ToLowerInvariant(), "Limpieza", _ =>
            {
                var result = SafetyGate.Confirmed(() => CleanupService.Exclusive(() => SpaceCleaner.Clean(item.Key[SpaceCleaner.Key.Length..], token)));
                done.Add($"{item.Title.Split(':')[0]}: {SizeText(result.Bytes)} liberados." + (result.Kept > 0 ? " Lo que está en uso se conservó." : ""));
            });
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Files))
            Part("Preparando los archivos", "Archivos", say =>
            {
                if (item.Target is not null)
                    SaveTarget(item.Target);
                var (plans, skipped) = MigrationService.PreviewMany(item.Paths!, token);
                pending.AddRange(skipped.Select(s => Path.GetFileName(s.Path) + ": " + s.Reason));
                var report = MigrationService.MoveMany(plans, token, new Relay<(int Done, int Total, string Name)>(p =>
                {
                    if (p.Name.Length > 0)
                        say($"Moviendo {p.Name} ({Math.Min(p.Done + 1, p.Total)} de {p.Total})");
                }));
                files.AddRange(report.Ids);
                pending.AddRange(report.Pending.Select(s => Path.GetFileName(s.Path) + ": " + s.Reason));
                cancelled |= report.Cancelled;
                if (report.Moved > 0)
                    done.Add($"{(report.Moved == 1 ? "1 archivo movido" : report.Moved + " archivos movidos")}: {SizeText(report.Bytes)} libres en C.");
            });
        // Antes y después, solo si se nota.
        var after = FreeSpace();
        if (done.Count > 0)
            LocalHistory.Add("Hecho", "Optimizar", string.Join(" ", done));
        // Al final se vuelve a medir: así se dice lo que quedó pendiente de verdad.
        Diagnosis? cause = null;
        if (check && !cancelled)
        {
            var index = step++;
            progress?.Report(new(index, total, "Comprobando cómo quedó el procesador…", StepState.Running));
            try
            {
                if (CpuTest.Measure(token) is { Braked: true } slow)
                    cause = BrakeCause.Now(slow.Gigahertz, token);
                progress?.Report(new(index, total, cause is null ? "Comprobado: el procesador trabaja a buena velocidad." : "El procesador sigue frenado: esto no puedo arreglarlo yo.",
                    cause is null ? StepState.Done : StepState.Attention));
            }
            catch (OperationCanceledException) { progress?.Report(new(index, total, "No llegué a comprobar el procesador.", StepState.Attention)); }
            catch (Exception ex) { progress?.Report(new(index, total, "No pude comprobar el procesador: " + ex.Message, StepState.Attention)); }
        }
        return new(done.ToArray(), pending.ToArray(), cancelled, after - before >= 50L * 1048576 ? $"Disco C: {SizeText(before)} → {SizeText(after)} libres." : null, cause);
    }
    // Distingue en «deshacer» los programas que no están en tu cuenta.
    private const string Mark = "*";
    private static long FreeSpace() => new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace;
    private sealed class Relay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    // Devuelve lo que se pueda; lo que falle queda registrado para volver a intentarlo.
    internal static OneClickResult Undo(CancellationToken token, IProgress<OneClickStep>? progress = null, int pace = 0)
    {
        var undo = LastUndo() ?? throw new InvalidOperationException("No hay nada que deshacer.");
        var settings = undo.Settings.ToList();
        var startup = undo.Startup.ToList();
        var files = undo.Files.ToList();
        var games = undo.Game ? new List<bool> { true } : [];
        var tweaks = (undo.Tweaks ?? []).ToList();
        var sleep = undo.Hibernation ? new List<bool> { true } : [];
        var pending = new List<string>();
        var ignored = new List<string>();
        int total = settings.Count + startup.Count + files.Count + games.Count + tweaks.Count + sleep.Count, count = 0, step = 0;
        int groups = new[] { settings.Count, startup.Count, files.Count, games.Count, tweaks.Count, sleep.Count }.Count(c => c > 0);
        bool cancelled = false;
        void Each<T>(List<T> list, string stage, string finished, Action<T> run)
        {
            if (cancelled || list.Count == 0)
                return;
            int index = step++, before = pending.Count, position = 0, all = list.Count;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var value in list.ToArray())
            {
                if (cancelled)
                    break;
                progress?.Report(new(index, groups, $"{stage} ({++position} de {all})…", StepState.Running));
                try
                {
                    token.ThrowIfCancellationRequested();
                    run(value);
                    list.Remove(value);
                    count++;
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Exception ex) { pending.Add(ex.Message); }
                finally { SaveUndo(new(undo.Date, settings.ToArray(), startup.ToArray(), files.ToArray(), games.Count > 0, tweaks.ToArray(), sleep.Count > 0)); }
            }
            Pause(watch, pace, token);
            var bad = pending.Skip(before).ToArray();
            progress?.Report(new(index, groups, bad.Length > 0 ? "Quedó pendiente: " + bad[0] : cancelled ? "Se detuvo aquí." : finished,
                bad.Length > 0 || cancelled ? StepState.Attention : StepState.Done, bad.Length > 1 ? string.Join("\n", bad.Take(30)) : null));
        }
        Each(games, "Quitando la prioridad del juego", "El modo juego quedó desactivado.", _ =>
        {
            GameBoostRuntime.Default.SetEnabled(false);
            GameBoostRuntime.RestoreNow();
        });
        Each(sleep, "Activando la hibernación. Acepta el permiso de Windows", "La hibernación volvió a activarse.", _ =>
        {
            Hibernation.Set(true);
            ignored.Add("hibernacion");
        });
        Each(tweaks, "Devolviendo los ajustes", "Los ajustes volvieron a como estaban.", id =>
        {
            if (id.StartsWith(BackgroundApps.Id, StringComparison.Ordinal))
                BackgroundApps.Set(id[BackgroundApps.Id.Length..], false);
            else if (id.StartsWith(FolderKey, StringComparison.Ordinal))
            {
                var name = id[FolderKey.Length..];
                var current = DownloadService.Current(name);
                DownloadService.RestoreEmpty(current, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name), name, MigrationNative.VolumeId(Path.GetPathRoot(current)!), true);
            }
            else
                GameTweaks.Default.Restore(id);
            ignored.Add(TweakKey + id);
        });
        Each(settings, "Devolviendo la energía", "La energía volvió a como estaba.", id =>
        {
            var result = OptimizationRuntime.Default.Restore(id);
            if (ChangeStatus.IsActive(result.Status))
                throw new IOException(result.Title + ": " + result.Detail);
            ignored.Add(result.Category);
        });
        Each(startup, "Devolviendo programas de inicio", "Tus programas vuelven a abrirse solos.", name =>
        {
            if (name.StartsWith(Mark, StringComparison.Ordinal))
            {
                StartupPrograms.Restore(name[Mark.Length..]);
                ignored.Add("inicio:" + name[Mark.Length..]);
                return;
            }
            var backup = StartupReview.History().FirstOrDefault(b => string.Equals(b.Entry.Name, name, StringComparison.OrdinalIgnoreCase));
            if (backup is not null && backup.State != "Restaurado")
                StartupReview.Restore(backup);
            ignored.Add("inicio:" + name);
        });
        var records = files.Count > 0 ? MigrationService.Records().ToDictionary(r => r.Id) : [];
        Each(files, "Devolviendo archivos a C", "Tus archivos volvieron a su sitio.", id =>
        {
            if (!records.TryGetValue(id, out var record))
                throw new IOException("Falta el registro de un archivo movido. Revísalo en Espacio.");
            if (record.Stage == "Traslado verificado")
                MigrationService.Restore(id, token);
            ignored.Add("archivo:" + record.Source);
        });
        // Lo que el usuario deshace no se vuelve a proponer.
        Ignore(ignored);
        LocalHistory.Add("Hecho", "Deshacer", count == total ? "Deshice lo último: todo volvió a como estaba." : $"Deshice {count} de {total} cambios.");
        return new([count == total ? "Todo volvió a como estaba." : $"Se devolvieron {count} de {total} cambios."], pending.ToArray(), cancelled);
    }
}
