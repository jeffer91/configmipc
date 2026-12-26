using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record DiskSize(string Path, long Bytes, int Files)
{
    public double GB => Math.Round(Bytes / 1073741824d, 2);
    public string Name => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path)) is { Length: > 0 } n ? n : Path;
}
internal sealed record DiskRecommendation(string Action, string Title, string Path, long Bytes, string How, string Tool)
{
    public double GB => Math.Round(Bytes / 1073741824d, 2);
}
internal sealed record SystemDiskAnalysis(DateTimeOffset Date, string Root, long TotalBytes, long FreeBytes, long MeasuredBytes, long Files,
    long Folders, long Skipped, long Linked, long CloudOnly, bool Partial, double Seconds, DiskSize[] LargestFolders, DiskSize[] LargestFiles,
    DiskRecommendation[] Recommendations, int Rules = 0)
{
    // Un análisis antiguo o hecho con reglas anteriores no debe dar consejos.
    internal bool IsCurrent(DateTimeOffset now) => Rules == SystemDiskAnalyzer.RulesVersion && now - Date < TimeSpan.FromDays(7);
    public long ShortfallBytes => SystemDiskAnalyzer.GoalShortfall(FreeBytes, TotalBytes);
    public long RecoverableBytes => Recommendations.Where(r => r.Action is SystemDiskAnalyzer.Move or SystemDiskAnalyzer.Clean or SystemDiskAnalyzer.Optimize)
        .Sum(r => r.Bytes);
}
// Paths the recommendations are built from; tests pass a synthetic layout.
internal sealed record DiskLayout(string Root, string Windows, string ProgramFiles, string ProgramFilesX86, string ProgramData, string Profile,
    string LocalAppData, string RoamingAppData, string Temp, (string Label, string Path)[] PersonalFolders)
{
    internal static DiskLayout Current(string root)
    {
        var personal = new List<(string, string)>();
        foreach (var route in DownloadService.Routes)
        {
            try
            {
                personal.Add((route.Label, DownloadService.Current(route.Name)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException) { }
        }
        return new(root, Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Path.GetTempPath(), personal.ToArray());
    }
}
internal sealed record DiskMeasurement(string Root, long Bytes, long Files, long Folders, long Skipped, long Linked, long CloudOnly, bool Partial,
    double Seconds, Dictionary<string, DiskSize> FolderSizes, DiskSize[] LargestFiles);

// Read-only measurement of the whole system volume: metadata from directory
// enumeration only (no file is opened), junctions/symlinks are not followed and
// cloud placeholders are not counted. Sizes are logical; hard links (WinSxS)
// are counted once per name, so Windows can look larger than it is.
internal static class SystemDiskAnalyzer
{
    internal const string Key = "system-disk-analysis";
    // Aumentar al cambiar las recomendaciones: los análisis guardados con otra versión dejan de mostrarse.
    internal const int RulesVersion = 4;
    internal const string Move = "Mover a D", Clean = "Limpiar", Optimize = "Optimizar", Review = "Revisar", Keep = "No tocar";
    private const long MB = 1048576, GB = 1073741824;
    private const int MaxDepth = 6;
    private static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(15);

    private const string PreviousKey = "system-disk-previous";
    internal static SystemDiskAnalysis? Previous() => LocalDatabase.Default.Read<SystemDiskAnalysis>(PreviousKey);
    // Las dos carpetas que más crecieron, sin repetir la carpeta que las contiene. Windows no cuenta: se administra solo.
    internal static (string Path, long Bytes)[] Grown(SystemDiskAnalysis before, SystemDiskAnalysis now)
    {
        if (before.Partial || now.Partial || !Same(before.Root, now.Root))
            return [];
        var old = before.LargestFolders.ToDictionary(f => f.Path, f => f.Bytes, StringComparer.OrdinalIgnoreCase);
        var windows = Path.Combine(now.Root, "Windows");
        var grown = now.LargestFolders.Where(f => old.ContainsKey(f.Path) && !Same(f.Path, windows) && !IsUnder(windows, f.Path))
            .Select(f => (f.Path, Bytes: f.Bytes - old[f.Path])).Where(f => f.Bytes >= 500 * MB).ToArray();
        return grown.Where(f => !grown.Any(g => !Same(g.Path, f.Path) && IsUnder(f.Path, g.Path) && g.Bytes >= f.Bytes * .7))
            .OrderByDescending(f => f.Bytes).Take(2).ToArray();
    }
    internal static SystemDiskAnalysis? Last() => LocalDatabase.Default.Read<SystemDiskAnalysis>(Key);
    internal static SystemDiskAnalysis? Current() => Last() is { } last && last.IsCurrent(DateTimeOffset.Now) ? last : null;
    // 40 % in integer arithmetic (rounded up) so the goal is exact to the byte.
    internal static long GoalShortfall(long free, long total) => total <= 0 ? 0 : Math.Max(0, (total * 2 + 4) / 5 - free);

    internal static SystemDiskAnalysis Analyze(CancellationToken token, IProgress<string>? progress = null, Func<bool>? shouldYield = null)
    {
        var sys = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("Unidad del sistema no disponible.");
        var measured = Measure(sys.Root, token, progress, shouldYield);
        token.ThrowIfCancellationRequested();
        var fresh = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? sys;
        var analysis = Build(measured, DiskLayout.Current(sys.Root), fresh.TotalBytes, fresh.FreeBytes, DateTimeOffset.Now);
        // El análisis anterior, si no es de hoy, queda para decir qué creció.
        if (Last() is { Partial: false } old && analysis.Date - old.Date > TimeSpan.FromHours(20))
            LocalDatabase.Default.Write(PreviousKey, old);
        LocalDatabase.Default.Write(Key, analysis);
        return analysis;
    }

    internal static SystemDiskAnalysis Build(DiskMeasurement m, DiskLayout layout, long total, long free, DateTimeOffset date)
    {
        var recommendations = Recommend(m, layout);
        var folders = m.FolderSizes.Values.Where(f => !Same(f.Path, m.Root) && Depth(m.Root, f.Path) <= 3)
            .OrderByDescending(f => f.Bytes).Take(60).ToArray();
        return new(date, m.Root, total, free, m.Bytes, m.Files, m.Folders, m.Skipped, m.Linked, m.CloudOnly, m.Partial, Math.Round(m.Seconds, 1),
            folders, m.LargestFiles.Take(60).ToArray(), recommendations, RulesVersion);
    }

    internal static DiskMeasurement Measure(string root, CancellationToken token, IProgress<string>? progress = null, Func<bool>? shouldYield = null)
    {
        var scanner = new Scanner(token, progress, shouldYield);
        var top = scanner.Run(Path.GetFullPath(root));
        return new(Path.GetFullPath(root), top.Bytes, scanner.Files, scanner.Folders, scanner.Skipped, scanner.Linked, scanner.CloudOnly,
            scanner.Partial, scanner.Clock.Elapsed.TotalSeconds, scanner.Sizes,
            scanner.Big.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Bytes).ToArray());
    }

    private sealed class Scanner(CancellationToken token, IProgress<string>? progress, Func<bool>? shouldYield)
    {
        private const int RecallOnOpen = 0x40000, RecallOnDataAccess = 0x400000;
        private static readonly EnumerationOptions Options = new()
        {
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false
        };
        internal readonly Stopwatch Clock = Stopwatch.StartNew();
        internal readonly Dictionary<string, DiskSize> Sizes = new(StringComparer.OrdinalIgnoreCase);
        internal readonly PriorityQueue<DiskSize, long> Big = new();
        internal long Files, Folders, Skipped, Linked, CloudOnly, Bytes;
        internal bool Partial;
        private long lastReport, lastYield;
        private string current = "";

        internal (long Bytes, int Files) Run(string path)
        {
            var result = Visit(path, 0);
            progress?.Report($"Análisis terminado · {Files:N0} archivos · {result.Bytes / (double)GB:N1} GB");
            return result;
        }

        private (long Bytes, int Files) Visit(string path, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth == 1)
                current = path;
            long bytes = 0;
            int files = 0;
            IEnumerator<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(path).EnumerateFileSystemInfos("*", Options).GetEnumerator();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Skipped++;
                return (0, 0);
            }
            using (entries)
            {
                while (!Partial)
                {
                    FileSystemInfo item;
                    try
                    {
                        if (!entries.MoveNext())
                            break;
                        item = entries.Current;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        Skipped++;
                        break;
                    }
                    var attributes = item.Attributes;
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                        {
                            Linked++;
                            continue;
                        }
                        Folders++;
                        var child = Visit(item.FullName, depth + 1);
                        bytes += child.Bytes;
                        files += child.Files;
                    }
                    else if (item is FileInfo file)
                    {
                        if ((attributes & FileAttributes.Offline) != 0 || ((int)attributes & (RecallOnOpen | RecallOnDataAccess)) != 0)
                        {
                            CloudOnly++;
                            continue;
                        }
                        long length;
                        try
                        {
                            length = file.Length;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            Skipped++;
                            continue;
                        }
                        bytes += length;
                        files++;
                        Files++;
                        Bytes += length;
                        if (length >= 100 * MB)
                        {
                            Big.Enqueue(new(file.FullName, length, 1), length);
                            if (Big.Count > 200)
                                Big.Dequeue();
                        }
                    }
                    if (((Files + Folders) & 1023) == 0)
                        Tick();
                }
            }
            if (depth <= MaxDepth && (depth <= 2 || bytes >= 50 * MB))
                Sizes[Path.TrimEndingDirectorySeparator(path)] = new(Path.TrimEndingDirectorySeparator(path), bytes, files);
            return (bytes, files);
        }

        private void Tick()
        {
            var now = Clock.ElapsedMilliseconds;
            if (now - lastReport >= 400)
            {
                lastReport = now;
                progress?.Report($"Analizando {current} · {Files:N0} archivos · {Bytes / (double)GB:N1} GB");
            }
            if (now - lastYield >= 2000)
            {
                lastYield = now;
                if (shouldYield?.Invoke() == true || Clock.Elapsed > MaxDuration)
                    Partial = true;
            }
        }
    }

    internal static DiskRecommendation[] Recommend(DiskMeasurement m, DiskLayout layout)
    {
        var list = new List<DiskRecommendation>();
        var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long Size(string? path) => path is not null && m.FolderSizes.TryGetValue(Path.TrimEndingDirectorySeparator(path), out var s) ? s.Bytes : 0;
        long FileSize(string path) => m.LargestFiles.FirstOrDefault(f => Same(f.Path, path))?.Bytes ?? 0;
        void Add(string action, string title, string path, long bytes, string how, string tool = "", long minimum = 200 * MB)
        {
            if (bytes < minimum || !OnRoot(m.Root, path))
                return;
            handled.Add(Path.TrimEndingDirectorySeparator(path));
            list.Add(new(action, title, path, bytes, how, tool));
        }
        IEnumerable<DiskSize> Children(string parent) => m.FolderSizes.Values.Where(f => IsChild(parent, f.Path));
        // Size of a folder without the parts already recommended separately (avoids counting them twice).
        long Remaining(DiskSize folder) => Math.Max(0, folder.Bytes - handled.Where(h => IsUnder(folder.Path, h)).Sum(h => Size(h) + FileSize(h)));

        // System files in the root.
        var hiber = Path.Combine(m.Root, "hiberfil.sys");
        Add(Optimize, "Archivo de hibernación", hiber, FileSize(hiber),
            "Si solo usas Apagar y Suspender, puedes quitarlo en Espacio. Se puede volver a activar. El PC puede encender algo más lento.", "", 100 * MB);
        var page = Path.Combine(m.Root, "pagefile.sys");
        Add(Review, "Memoria virtual (archivo de paginación)", page, FileSize(page),
            "Puede ubicarse en D: Rendimiento > Opciones avanzadas > Memoria virtual. Deja uno pequeño en C si quieres volcados de error. " +
            "Requiere reiniciar.", "memoria-virtual", 100 * MB);
        var swap = Path.Combine(m.Root, "swapfile.sys");
        Add(Keep, "Intercambio de apps de Windows", swap, FileSize(swap), "Lo administra Windows junto a la memoria virtual.", "", 100 * MB);
        var dump = Path.Combine(layout.Windows, "MEMORY.DMP");
        Add(Clean, "Volcado de memoria de un error", dump, FileSize(dump),
            "Almacenamiento de Windows > Archivos temporales > «Archivos de volcado de memoria».", "windows-storage", 100 * MB);

        // Windows: clean only through Windows tools.
        Add(Clean, "Instalación anterior de Windows", Path.Combine(m.Root, "Windows.old"), Size(Path.Combine(m.Root, "Windows.old")),
            "Almacenamiento de Windows > Archivos temporales > «Instalaciones anteriores de Windows».", "windows-storage", 100 * MB);
        Add(Clean, "Papelera de reciclaje", Path.Combine(m.Root, "$Recycle.Bin"), Size(Path.Combine(m.Root, "$Recycle.Bin")),
            "Revisa y vacía la papelera.", "papelera", 100 * MB);
        Add(Clean, "Temporales de tu usuario", layout.Temp, Size(layout.Temp),
            "Espacio > Limpieza (temporales antiguos) o Almacenamiento de Windows > Archivos temporales. No borres archivos en uso.", "limpieza", 100 * MB);
        var winTemp = Path.Combine(layout.Windows, "Temp");
        Add(Clean, "Temporales de Windows", winTemp, Size(winTemp), "Almacenamiento de Windows > Archivos temporales.", "windows-storage", 100 * MB);
        var update = Path.Combine(layout.Windows, "SoftwareDistribution", "Download");
        Add(Clean, "Descargas de Windows Update", update, Size(update),
            "Almacenamiento de Windows > Archivos temporales > «Limpieza de Windows Update».", "windows-storage", 100 * MB);
        var wer = Path.Combine(layout.ProgramData, "Microsoft", "Windows", "WER");
        Add(Clean, "Informes de errores de Windows", wer, Size(wer),
            "Almacenamiento de Windows > Archivos temporales > «Informes de errores de Windows».", "windows-storage", 100 * MB);
        var winsxs = Path.Combine(layout.Windows, "WinSxS");
        Add(Keep, "Componentes de Windows (WinSxS)", winsxs, Size(winsxs),
            "No borrar. El tamaño incluye archivos compartidos con Windows (enlaces) y aparenta más de lo que ocupa. Se reduce con " +
            "Almacenamiento de Windows > Archivos temporales.", "windows-storage");
        var installer = Path.Combine(layout.Windows, "Installer");
        Add(Keep, "Instaladores registrados de Windows", installer, Size(installer),
            "No borrar: Windows los necesita para reparar y desinstalar programas.");
        long windowsRest = Size(layout.Windows) - new[] { winTemp, update, winsxs, installer }.Sum(Size) - FileSize(dump);
        Add(Keep, "Windows", layout.Windows, Math.Max(0, windowsRest), "Sistema operativo. Se mantiene en C.");

        // ProgramData.
        var packageCache = Path.Combine(layout.ProgramData, "Package Cache");
        Add(Review, "Caché de instaladores (Visual Studio y otros)", packageCache, Size(packageCache),
            "No lo borres a mano: se reduce desinstalando o modificando esos programas.", "programas", 500 * MB);
        long programDataRest = Size(layout.ProgramData) - Size(packageCache) - Size(wer);
        Add(Keep, "Datos compartidos de programas (ProgramData)", layout.ProgramData, Math.Max(0, programDataRest),
            "Configuración y licencias de programas. No se mueve en bloque.");

        // Programs.
        foreach (var programs in new[] { layout.ProgramFiles, layout.ProgramFilesX86 }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var program in Children(programs).OrderByDescending(p => p.Bytes))
            {
                var name = program.Name;
                if (SystemPrograms.Contains(name))
                    continue;
                if (string.Equals(name, "WindowsApps", StringComparison.OrdinalIgnoreCase))
                {
                    Add(Review, "Apps de Microsoft Store", program.Path, program.Bytes,
                        "Configuración > Aplicaciones > Aplicaciones instaladas > «Mover» (si la app lo permite) y cambia " +
                        "«Dónde se guarda el contenido nuevo» a D.", "apps-windows", 1 * GB);
                    continue;
                }
                if (FixedPrograms.TryGetValue(name, out var fixedProgram))
                {
                    Add(fixedProgram.Action, "Programa: " + name, program.Path, program.Bytes, fixedProgram.How, "", 500 * MB);
                    continue;
                }
                var launcher = Launchers.FirstOrDefault(l => name.Contains(l.Key, StringComparison.OrdinalIgnoreCase));
                if (launcher.Key is not null)
                    Add(Move, "Juegos y lanzador: " + name, program.Path, program.Bytes, launcher.Value, "programas", 500 * MB);
                else
                    Add(Move, "Programa: " + name, program.Path, program.Bytes,
                        "Desinstálalo y reinstálalo eligiendo D, o usa la opción de mover del propio programa si la tiene. " +
                        "Consulta Programas > Ubicación de programas.", "programas", 500 * MB);
            }
        }

        // Personal folders still on C.
        foreach (var (label, path) in layout.PersonalFolders)
        {
            if (!OnRoot(m.Root, path) || Same(path, layout.Profile))
                continue;
            Add(Move, "Carpeta personal: " + label, path, Size(path),
                "Redirígela a D en Espacio > Descargas (carpetas personales) y luego mueve los archivos existentes con Espacio > Traslados.",
                "carpetas");
            handled.Add(Path.TrimEndingDirectorySeparator(path));
        }

        // AppData: data and caches belong to each application.
        var appData = Path.Combine(layout.Profile, "AppData");
        var edge = Path.Combine(layout.LocalAppData, "Microsoft", "Edge");
        Add(Review, "Datos y caché del navegador: Edge", edge, Size(edge),
            "El tamaño incluye tus datos, no solo la caché. Borra caché e imágenes desde el navegador (Ctrl+Mayús+Supr). No muevas su perfil.", "", 500 * MB);
        foreach (var app in Children(layout.LocalAppData).OrderByDescending(a => a.Bytes))
        {
            if (Same(app.Path, layout.Temp) || handled.Contains(app.Path))
                continue;
            if (DevCaches.TryGetValue(app.Name, out var cache))
                Add(cache.Movable ? Move : Review, "Caché de desarrollo: " + app.Name, app.Path, app.Bytes, cache.How,
                    cache.Movable ? "caches" : "", 300 * MB);
            else if (Browsers.Any(b => string.Equals(b, app.Name, StringComparison.OrdinalIgnoreCase)))
                Add(Review, "Datos y caché del navegador: " + app.Name, app.Path, app.Bytes,
                    "El tamaño incluye tus datos, no solo la caché. Borra caché e imágenes desde el navegador (Ctrl+Mayús+Supr). No muevas su perfil.", "", 500 * MB);
            else if (string.Equals(app.Name, "CrashDumps", StringComparison.OrdinalIgnoreCase))
                Add(Clean, "Volcados de errores de programas", app.Path, app.Bytes,
                    "Almacenamiento de Windows > Archivos temporales.", "windows-storage", 100 * MB);
            else if (string.Equals(app.Name, "Packages", StringComparison.OrdinalIgnoreCase))
                Add(Review, "Datos de apps de Microsoft Store", app.Path, app.Bytes,
                    "Revisa cada app en Configuración > Aplicaciones (opciones avanzadas: restablecer o mover).", "apps-windows", 1 * GB);
            else
                Add(Review, "Datos de aplicación: " + app.Name, app.Path, Remaining(app),
                    "Datos o caché de ese programa. Revisa sus opciones: muchos permiten cambiar o limpiar su caché. No muevas AppData completo.",
                    "", 1 * GB);
        }
        foreach (var parent in new[] { layout.RoamingAppData, Path.Combine(appData, "LocalLow") })
            foreach (var app in Children(parent))
                Add(Review, "Datos de aplicación: " + app.Name, app.Path, app.Bytes,
                    "Configuración o datos de ese programa. Revisa sus opciones; no muevas AppData completo.", "", 1 * GB);

        // Large virtual disks (WSL, Docker, VMs) anywhere on C.
        foreach (var disk in m.LargestFiles.Where(f => f.Path.EndsWith(".vhdx", StringComparison.OrdinalIgnoreCase) ||
            f.Path.EndsWith(".vhd", StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith(".vmdk", StringComparison.OrdinalIgnoreCase)))
            Add(Move, "Disco virtual: " + Path.GetFileName(disk.Path), disk.Path, disk.Bytes,
                "WSL: «wsl --manage <distribución> --move D:\\WSL». Docker Desktop: Settings > Resources > Disk image location. " +
                "Máquinas virtuales: muévelas desde su programa.", "", 1 * GB);

        // Rest of the profile.
        foreach (var folder in Children(layout.Profile).OrderByDescending(f => f.Bytes))
        {
            if (Same(folder.Path, appData) || handled.Contains(folder.Path))
                continue;
            if (DevCaches.TryGetValue(folder.Name, out var cache))
                Add(cache.Movable ? Move : Review, "Caché de desarrollo: " + folder.Name, folder.Path, folder.Bytes, cache.How,
                    cache.Movable ? "caches" : "", 300 * MB);
            else if (folder.Name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase))
                Add(Review, "OneDrive", folder.Path, Remaining(folder),
                    "Activa «Archivos a petición» o cambia la carpeta de OneDrive a D desde su configuración.", "", 1 * GB);
            else
                Add(Move, "Carpeta del perfil: " + folder.Name, folder.Path, Remaining(folder),
                    "Si son tus archivos o proyectos, muévelos a D con Espacio > Traslados o desde el Explorador.", "traslados", 1 * GB);
        }

        // Other folders in the root of C.
        foreach (var folder in Children(m.Root).OrderByDescending(f => f.Bytes))
        {
            var name = folder.Name;
            if (RootSystem.Contains(name) || handled.Contains(folder.Path) || Same(folder.Path, layout.Windows) ||
                Same(folder.Path, layout.ProgramFiles) || Same(folder.Path, layout.ProgramFilesX86) || Same(folder.Path, layout.ProgramData))
                continue;
            if (string.Equals(name, "XboxGames", StringComparison.OrdinalIgnoreCase))
                Add(Move, "Juegos de Xbox", folder.Path, folder.Bytes,
                    "App Xbox > Configuración > Opciones de instalación: elige D y usa «Mover» en cada juego.", "", 500 * MB);
            else if (DriverLeftovers.Contains(name))
                Add(Review, "Archivos de instalación de controladores: " + name, folder.Path, folder.Bytes,
                    "Suelen ser instaladores ya extraídos. Si el controlador está instalado y funciona, puedes borrarlos desde el Explorador.",
                    "", 300 * MB);
            else
                Add(Review, "Carpeta en la raíz de C: " + name, folder.Path, Remaining(folder),
                    "Origen no confirmado. Si son tus datos, muévelos con Traslados; si es de un programa, revísalo en Programas.", "traslados", 500 * MB);
        }

        return list.OrderBy(r => Array.IndexOf(Order, r.Action)).ThenByDescending(r => r.Bytes).ToArray();
    }

    internal static string Report(SystemDiskAnalysis a, VolumeInfo? now = null)
    {
        const double G = 1073741824d;
        var b = new System.Text.StringBuilder();
        void Line(string text = "") => b.Append(text).Append("\r\n");
        string Gb(long bytes) => (bytes / G).ToString("N2") + " GB";
        Line("ConfigMiPC · Informe del disco C");
        Line("Generado: " + DateTimeOffset.Now.ToString("g"));
        Line(new string('=', 72));
        Line($"Análisis: {a.Date:g} · {a.Seconds:N0} s · {(a.Partial ? "PARCIAL (repite el análisis para completarlo)" : "completo")}");
        var total = now?.TotalBytes ?? a.TotalBytes;
        var free = now?.FreeBytes ?? a.FreeBytes;
        if (total > 0)
        {
            Line($"Unidad {a.Root} · {Gb(total)} en total · {Gb(free)} libres ({100d * free / total:N0} %) · estado " +
                SystemStorageReview.Level(free, total));
            var shortfall = GoalShortfall(free, total);
            Line(shortfall > 0 ? $"Meta: 40 % libre. Faltan {Gb(shortfall)}." : "Meta de 40 % libre cumplida.");
        }
        Line($"Medido: {Gb(a.MeasuredBytes)} en {a.Files:N0} archivos y {a.Folders:N0} carpetas · {a.Skipped:N0} carpetas sin acceso · " +
            $"{a.Linked:N0} enlaces no seguidos · {a.CloudOnly:N0} archivos solo en la nube (no ocupan C).");
        Line($"Mover, limpiar y optimizar lo recomendado liberaría hasta {Gb(a.RecoverableBytes)}.");
        foreach (var (title, actions) in new (string, string[])[] { ("QUÉ MOVER A D", new[] { Move }),
            ("QUÉ LIMPIAR U OPTIMIZAR", new[] { Clean, Optimize }), ("REVISAR ANTES DE DECIDIR", new[] { Review }), ("NO TOCAR", new[] { Keep }) })
        {
            var rows = a.Recommendations.Where(r => actions.Contains(r.Action)).ToArray();
            Line();
            Line($"== {title} · {rows.Length} · {Gb(rows.Sum(r => r.Bytes))} ==");
            if (rows.Length == 0)
                Line("   (nada)");
            int n = 0;
            foreach (var r in rows)
            {
                Line($"{++n,2}. [{r.Action}] {r.Title} — {Gb(r.Bytes)}");
                Line("    Ruta: " + r.Path);
                Line("    Cómo: " + r.How);
            }
        }
        Line();
        Line("== CARPETAS MÁS GRANDES (hasta tres niveles) ==");
        foreach (var f in a.LargestFolders)
            Line($"{Gb(f.Bytes),12}  {f.Files,9:N0} archivos  {f.Path}");
        Line();
        Line("== ARCHIVOS MÁS GRANDES (100 MB o más) ==");
        foreach (var f in a.LargestFiles)
            Line($"{Gb(f.Bytes),12}  {f.Path}");
        Line();
        Line("Notas: tamaños lógicos leídos de los metadatos; no se abrió, movió ni borró ningún archivo. WinSxS y otras carpetas de " +
            "Windows comparten archivos (enlaces físicos) y aparentan ocupar más. Las carpetas sin acceso no se suman.");
        return b.ToString();
    }

    private static readonly string[] Order = [Move, Clean, Optimize, Review, Keep];
    private static readonly HashSet<string> SystemPrograms = new(StringComparer.OrdinalIgnoreCase)
    {
        "Common Files", "Windows Defender", "Windows Defender Advanced Threat Protection", "Windows Mail", "Windows Media Player",
        "Windows NT", "Windows Photo Viewer", "Windows Portable Devices", "Windows Security", "Windows Sidebar", "WindowsPowerShell",
        "Internet Explorer", "Microsoft Update Health Tools", "ModifiableWindowsApps", "Reference Assemblies", "MSBuild", "dotnet",
        "Windows Kits", "Microsoft SDKs", "Microsoft.NET", "Uninstall Information", "PCHealthCheck", "WindowsApps"
    };
    // Programs that cannot simply be reinstalled on D.
    private static readonly Dictionary<string, (string Action, string How)> FixedPrograms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EA"] = (Keep, "Antitrampas de los juegos de EA. Debe quedarse en C."),
        ["Electronic Arts"] = (Keep, "La app de EA. Los juegos se mueven desde ella; la app se queda en C."),
        ["Dropbox"] = (Keep, "Ocupa poco y se actualiza solo; no compensa moverlo."),
        ["Microsoft"] = (Keep, "Componentes de Windows (Edge, WebView2, Copilot). Se actualizan solos y no se pueden mover."),
        ["Microsoft Office"] = (Review, "Office no permite elegir la unidad al instalarse; se queda en C salvo con la Herramienta de " +
            "implementación de Office (avanzado)."),
        ["Microsoft Visual Studio"] = (Review, "Solo al reinstalar: el instalador de Visual Studio permite elegir D para el IDE, la " +
            "caché de descargas y los componentes compartidos."),
        ["NVIDIA Corporation"] = (Keep, "Controladores de video y su software; deben quedarse en C."),
        ["Intel"] = (Keep, "Controladores y su software; deben quedarse en C."),
        ["AMD"] = (Keep, "Controladores y su software; deben quedarse en C."),
        ["Realtek"] = (Keep, "Controladores de audio o red; deben quedarse en C.")
    };
    private static readonly HashSet<string> RootSystem = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Users", "$Recycle.Bin", "Windows.old", "System Volume Information",
        "Recovery", "PerfLogs", "$WinREAgent", "$SysReset", "$Windows.~BT", "$Windows.~WS", "Config.Msi", "Documents and Settings", "OneDriveTemp",
        "$GetCurrent", "ESD"
    };
    private static readonly HashSet<string> DriverLeftovers = new(StringComparer.OrdinalIgnoreCase) { "NVIDIA", "AMD", "Intel", "Drivers", "SWSetup" };
    private static readonly string[] Browsers = ["Google", "BraveSoftware", "Mozilla", "Opera Software", "Vivaldi"];
    private static readonly KeyValuePair<string, string>[] Launchers =
    [
        new("Steam", "Steam > Configuración > Almacenamiento: agrega una biblioteca en D y mueve cada juego con «Mover»."),
        new("Epic Games", "Epic: desinstala el juego y vuelve a instalarlo en D, o muévelo y usa «Verificar» desde la biblioteca."),
        new("EA Games", "EA app > Configuración > Descarga: ubicación en D; reinstala o mueve los juegos desde la app."),
        new("Ubisoft", "Ubisoft Connect > Configuración > Descargas: ubicación en D; mueve o reinstala los juegos."),
        new("Riot Games", "Reinstala los juegos de Riot eligiendo D."),
        new("Battle.net", "Battle.net > Configuración > Descargas: ubicación en D; usa «Mover» en cada juego."),
        new("GOG Galaxy", "GOG Galaxy > Configuración > Instalación: ubicación en D; mueve o reinstala los juegos.")
    ];
    private static readonly Dictionary<string, (bool Movable, string How)> DevCaches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["npm-cache"] = (true, "Espacio > Cachés: configura npm en D. La caché vieja puede borrarse después con «npm cache clean --force»."),
        ["pip"] = (true, "Espacio > Cachés: configura pip en D. La caché vieja se limpia con «pip cache purge»."),
        ["uv"] = (true, "Espacio > Cachés: configura uv en D. La caché vieja se limpia con «uv cache clean»."),
        ["NuGet"] = (true, "Espacio > Cachés: configura NuGet en D. La caché HTTP se limpia con «dotnet nuget locals all --clear»."),
        [".nuget"] = (false, "Paquetes de .NET. Se limpian con «dotnet nuget locals global-packages --clear» y se descargan otra vez al compilar."),
        ["Yarn"] = (false, "Cambia la caché con «yarn config set cache-folder D:\\…» o límpiala con «yarn cache clean»."),
        ["pnpm"] = (false, "Cambia el almacén con «pnpm config set store-dir D:\\…» o límpialo con «pnpm store prune»."),
        [".gradle"] = (false, "Define la variable GRADLE_USER_HOME en D o limpia «caches» con Gradle cerrado."),
        [".m2"] = (false, "Cambia «localRepository» en settings.xml de Maven a D."),
        [".cache"] = (false, "Cachés de varias herramientas; revisa qué herramienta la usa antes de borrar."),
        [".android"] = (false, "Emuladores de Android: mueve los AVD con la variable ANDROID_AVD_HOME en D."),
        ["Docker"] = (false, "Docker Desktop: Settings > Resources > Disk image location en D.")
    };

    private static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b),
        StringComparison.OrdinalIgnoreCase);
    private static bool OnRoot(string root, string path) => !string.IsNullOrWhiteSpace(path) && string.Equals(Path.GetPathRoot(path),
        Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase);
    private static bool IsChild(string parent, string path)
    {
        if (string.IsNullOrWhiteSpace(parent))
            return false;
        var dir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));
        return dir is not null && Same(dir, parent);
    }
    private static bool IsUnder(string parent, string path)
    {
        var p = Path.TrimEndingDirectorySeparator(parent);
        return !Same(p, path) && path.StartsWith(p.EndsWith(Path.DirectorySeparatorChar) ? p : p + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }
    private static int Depth(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative == "." ? 0 : relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length;
    }
}
