using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum OneClickKind { Energy, Startup, Temporaries, Files, Bin }
internal sealed record OneClickItem(string Key, OneClickKind Kind, string Title, string Detail, bool Suggested, long Bytes = 0, string[]? Paths = null,
    StartupEntry? Startup = null, VolumeInfo? Target = null);
internal enum ReviewState { Good, Improve, Unknown }
// Lo que se comprobó en cada parte, para que el usuario siempre vea un resultado.
internal sealed record ReviewLine(string Area, string Text, ReviewState State, string? Page = null);
internal sealed record OneClickReview(OneClickItem[] Items, ReviewLine[] Lines)
{
    internal int Suggested => Items.Count(i => i.Suggested);
    internal bool Complete => Lines.All(l => l.State != ReviewState.Unknown);
}
internal sealed record OneClickUndo(DateTimeOffset Date, Guid[] Settings, string[] Startup, Guid[] Files)
{
    internal bool Empty => Settings.Length + Startup.Length + Files.Length == 0;
}
internal sealed record OneClickResult(string[] Done, string[] Pending, bool Cancelled);

// Un solo botón: revisa sin cambiar nada, propone una lista corta y aplica solo lo que el usuario aceptó.
internal static class OneClick
{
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
        OneClickKind.Temporaries or OneClickKind.Bin => [],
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
    // Solo lectura. Cada parte es independiente: si una falla, se dice y las demás continúan.
    internal static OneClickReview Review(CancellationToken token, int maxSeconds = 15, Func<bool>? shouldYield = null, IProgress<(int Done, int Total, string Stage)>? progress = null)
    {
        var items = new List<OneClickItem>();
        var lines = new List<ReviewLine>();
        int step = 0;
        void Part(string area, string? page, Func<(OneClickItem[] Found, string Text)> read)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report((step++, 4, "Revisando: " + area.ToLowerInvariant()));
            try
            {
                var (found, text) = read();
                items.AddRange(found);
                lines.Add(new(area, text, found.Any(i => i.Suggested) ? ReviewState.Improve : ReviewState.Good, page));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Trace.WriteLine($"Optimizar, {area}: {ex}");
                lines.Add(new(area, "No se pudo revisar: " + ex.Message, ReviewState.Unknown, page));
            }
        }
        var ignored = Ignored().ToHashSet(StringComparer.OrdinalIgnoreCase);
        Part("Energía", null, () =>
        {
            var engine = OptimizationRuntime.Default;
            var checks = engine.Plan();
            var found = Energy(engine).Where(i => !ignored.Contains(i.Key)).ToArray();
            return (found, found.Length > 0 ? "Se puede mejorar." : checks.FirstOrDefault(c => c.State == CheckState.Deferred) is { } wait ? wait.Reason :
                checks.Any(c => c.State == CheckState.Correct) ? "Ya está al máximo." : "Windows no ofrece ajustes en este PC.");
        });
        Part("Arranque", "programas", () =>
        {
            var active = StartupReview.Active();
            var found = StartupReview.Optional().Select(s => new OneClickItem("inicio:" + s.Entry.Name, OneClickKind.Startup, s.Name + ": no abrir al encender el PC",
                "El PC arranca más ligero. Podrás abrirlo tú cuando quieras.", true, Startup: s.Entry)).Where(i => !ignored.Contains(i.Key)).ToArray();
            return (found, found.Length > 0 ? $"{found.Length} de {active.Length} programas no necesitan abrirse solos." :
                active.Length == 0 ? "Ningún programa tuyo se abre solo." : active.Length == 1 ? "1 programa se abre solo. Puedes revisarlo." : $"{active.Length} programas se abren solos. Puedes revisarlos.");
        });
        Part("Basura", "espacio", () =>
        {
            var found = new List<OneClickItem>();
            var old = OldTemporaries.Find(token);
            if (old.Bytes >= TemporaryMinimum)
                found.Add(new("temporales", OneClickKind.Temporaries, "Borrar temporales viejos", $"Hasta {SizeText(old.Bytes)} sin usar desde hace más de dos semanas.", true, old.Bytes));
            var root = Path.GetPathRoot(Environment.SystemDirectory)!;
            var bin = RecycleBin.Read(root);
            // Vaciarla no se puede deshacer: el usuario decide marcarla.
            if (bin.Bytes >= TemporaryMinimum)
                found.Add(new("papelera", OneClickKind.Bin, "Vaciar la papelera", $"{SizeText(bin.Bytes)}. No se podrá recuperar.", false, bin.Bytes));
            return (found.ToArray(), found.Count > 0 ? $"Se pueden liberar {SizeText(found.Sum(f => f.Bytes))}." : "Casi no hay nada que limpiar.");
        });
        Part("Disco C", "espacio", () =>
        {
            var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("no se encontró el disco de Windows.");
            var missing = SystemDiskAnalyzer.GoalShortfall(system.FreeBytes, system.TotalBytes);
            if (missing <= 0)
                return ([], "Tiene espacio de sobra.");
            var file = FindFiles(missing, token, maxSeconds, shouldYield, ignored);
            return file is not null ? ([file], $"Se pueden pasar {SizeText(file.Bytes)} a {file.Target!.Root[..1]}.")
                : ([], $"Le faltan {SizeText(missing)} para ir holgado, pero no hay archivos tuyos grandes que mover.");
        });
        return new(items.ToArray(), lines.ToArray());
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

    internal static OneClickResult Apply(IReadOnlyList<OneClickItem> items, CancellationToken token, IProgress<(int Done, int Total, string Stage)>? progress = null)
    {
        var done = new List<string>();
        var pending = new List<string>();
        var settings = new List<Guid>();
        var startup = new List<string>();
        var files = new List<Guid>();
        bool cancelled = false;
        void Remember()
        {
            var undo = new OneClickUndo(DateTimeOffset.Now, settings.ToArray(), startup.ToArray(), files.ToArray());
            if (!undo.Empty)
                SaveUndo(undo);
        }
        int step = 0;
        void Part(string stage, string failure, Action run)
        {
            if (cancelled)
                return;
            progress?.Report((step++, items.Count, stage));
            try
            {
                token.ThrowIfCancellationRequested();
                run();
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception ex) { pending.Add(failure + ": " + ex.Message); }
            finally { Remember(); }
        }
        var categories = items.Where(i => i.Kind == OneClickKind.Energy).Select(i => i.Key).ToArray();
        if (categories.Length > 0)
            Part("Ajustando la energía", "Energía", () =>
            {
                var engine = OptimizationRuntime.Default;
                var before = SpeedProbe.Measure(token);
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
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Startup))
            Part("Aligerando el arranque", item.Startup!.Name, () =>
            {
                StartupReview.Disable(item.Startup!);
                startup.Add(item.Startup!.Name);
            });
        if (startup.Count > 0)
            done.Add(startup.Count == 1 ? "1 programa ya no se abrirá al encender." : $"{startup.Count} programas ya no se abrirán al encender.");
        if (items.Any(i => i.Kind == OneClickKind.Temporaries))
            Part("Borrando temporales", "Temporales", () =>
            {
                var result = SafetyGate.Confirmed(() => CleanupService.Exclusive(() => OldTemporaries.Remove(token)));
                done.Add($"Temporales borrados: {SizeText(result.Bytes)}." + (result.Kept > 0 ? " Los que están en uso se conservaron." : ""));
            });
        if (items.FirstOrDefault(i => i.Kind == OneClickKind.Bin) is { } bin)
            Part("Vaciando la papelera", "Papelera", () =>
            {
                var root = Path.GetPathRoot(Environment.SystemDirectory)!;
                RecycleBin.EmptyFromWorker(root);
                if (RecycleBin.Read(root).Items > 0)
                    throw new IOException("quedaron elementos dentro.");
                done.Add($"Papelera vacía: {SizeText(bin.Bytes)}.");
            });
        foreach (var item in items.Where(i => i.Kind == OneClickKind.Files))
            Part("Moviendo archivos", "Archivos", () =>
            {
                if (item.Target is not null)
                    SaveTarget(item.Target);
                var (plans, skipped) = MigrationService.PreviewMany(item.Paths!, token);
                pending.AddRange(skipped.Select(s => Path.GetFileName(s.Path) + ": " + s.Reason));
                var report = MigrationService.MoveMany(plans, token, new Relay<(int Done, int Total, string Name)>(p =>
                    progress?.Report((p.Done, p.Total, "Moviendo " + p.Name))));
                files.AddRange(report.Ids);
                pending.AddRange(report.Pending.Select(s => Path.GetFileName(s.Path) + ": " + s.Reason));
                cancelled |= report.Cancelled;
                if (report.Moved > 0)
                    done.Add($"{(report.Moved == 1 ? "1 archivo movido" : report.Moved + " archivos movidos")}: {SizeText(report.Bytes)} libres en C.");
            });
        return new(done.ToArray(), pending.ToArray(), cancelled);
    }
    private sealed class Relay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    // Devuelve lo que se pueda; lo que falle queda registrado para volver a intentarlo.
    internal static OneClickResult Undo(CancellationToken token, IProgress<(int Done, int Total, string Stage)>? progress = null)
    {
        var undo = LastUndo() ?? throw new InvalidOperationException("No hay nada que deshacer.");
        var settings = undo.Settings.ToList();
        var startup = undo.Startup.ToList();
        var files = undo.Files.ToList();
        var pending = new List<string>();
        var ignored = new List<string>();
        int total = settings.Count + startup.Count + files.Count, count = 0;
        bool cancelled = false;
        void Each<T>(List<T> list, string stage, Action<T> run)
        {
            foreach (var value in list.ToArray())
            {
                if (cancelled)
                    return;
                progress?.Report((count, total, stage));
                try
                {
                    token.ThrowIfCancellationRequested();
                    run(value);
                    list.Remove(value);
                    count++;
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Exception ex) { pending.Add(ex.Message); }
                finally { SaveUndo(new(undo.Date, settings.ToArray(), startup.ToArray(), files.ToArray())); }
            }
        }
        Each(settings, "Devolviendo la energía", id =>
        {
            var result = OptimizationRuntime.Default.Restore(id);
            if (ChangeStatus.IsActive(result.Status))
                throw new IOException(result.Title + ": " + result.Detail);
            ignored.Add(result.Category);
        });
        Each(startup, "Devolviendo programas de inicio", name =>
        {
            var backup = StartupReview.History().FirstOrDefault(b => string.Equals(b.Entry.Name, name, StringComparison.OrdinalIgnoreCase));
            if (backup is not null && backup.State != "Restaurado")
                StartupReview.Restore(backup);
            ignored.Add("inicio:" + name);
        });
        var records = files.Count > 0 ? MigrationService.Records().ToDictionary(r => r.Id) : [];
        Each(files, "Devolviendo archivos a C", id =>
        {
            if (!records.TryGetValue(id, out var record))
                throw new IOException("Falta el registro de un archivo movido. Revísalo en Espacio.");
            if (record.Stage == "Traslado verificado")
                MigrationService.Restore(id, token);
            ignored.Add("archivo:" + record.Source);
        });
        // Lo que el usuario deshace no se vuelve a proponer.
        Ignore(ignored);
        return new([count == total ? "Todo volvió a como estaba." : $"Se devolvieron {count} de {total} cambios."], pending.ToArray(), cancelled);
    }
}
