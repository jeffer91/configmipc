using System.IO;
using System.Windows;
using System.Windows.Controls;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Espacio: una meta y una lista corta de acciones, de la más fácil a la más difícil.
    private void SpaceView()
    {
        var page = new StackPanel { MaxWidth = 820, Margin = new Thickness(18, 22, 18, 12) };
        content.Children.Add(page);
        var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem);
        SystemDiskAnalysis? analysis = null;
        try
        {
            analysis = SystemDiskAnalyzer.Current();
        }
        catch (Exception ex) { status.Text = "No se pudo leer el análisis: " + ex.Message; }
        var missing = system is null ? 0 : SystemDiskAnalyzer.GoalShortfall(system.FreeBytes, system.TotalBytes);
        page.Children.Add(HomeText(system is null ? "No se pudo leer el disco" : missing > 0 ? $"Libera {SizeText(missing)}" : "Tienes espacio suficiente", 30, "#172033", true));
        var detail = HomeText(system is null ? "Vuelve a abrir esta pantalla." : missing > 0 ? $"Así tendrás libre el 40 % del disco {HomeSummary.Letter(system)}."
            : $"El disco {HomeSummary.Letter(system)} ya tiene libre al menos el 40 %.", 16, "#64748B");
        detail.Margin = new Thickness(0, 4, 0, 22);
        page.Children.Add(detail);

        var rows = new StackPanel();
        void Row(string title, string text, string label, Func<Task> action, bool primary = false)
        {
            var button = new Button { Content = label, MinWidth = 120, MinHeight = 38, Padding = new Thickness(16, 7, 16, 7), FontSize = 14,
                Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (primary)
            {
                button.Background = button.BorderBrush = Brush("#2563EB");
                button.Foreground = Brush("#FFFFFF");
            }
            System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + title);
            button.Click += async (_, _) => { try { await action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(HomeText(title, 16, "#172033", true));
            words.Children.Add(HomeText(text, 13, "#64748B"));
            var line = new DockPanel();
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
            line.Children.Add(words);
            rows.Children.Add(HomeCard(line, new Thickness(20, 14, 20, 14), new Thickness(0, 0, 0, 10)));
        }
        Task Go(NavigationRoute route)
        {
            NavigateRoute(route);
            return Task.CompletedTask;
        }
        if (analysis is null)
            Row("Busca qué ocupa espacio", "Solo mira el tamaño de los archivos. No borra nada. Tarda unos minutos.", "Analizar", AnalyzeDisk, primary: true);
        if (system is not null)
        {
            try
            {
                var bin = RecycleBin.Read(system.Root);
                if (bin.Items > 0)
                    Row("Papelera", $"{SizeText(bin.Bytes)} · {bin.Items:N0} elementos", "Vaciar", () => EmptyBin(system.Root));
            }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Papelera: " + ex.Message); }
        }
        var advice = analysis?.Recommendations ?? [];
        var windows = advice.Where(r => r.Action == SystemDiskAnalyzer.Clean && r.Tool is "windows-storage" or "limpieza").Sum(r => r.Bytes);
        if (windows > 0)
            Row("Archivos temporales", $"Hasta {SizeText(windows)} · se limpian con la herramienta de Windows", "Abrir", () =>
            {
                WindowsQuery.Open("ms-settings:storagesense");
                return Task.CompletedTask;
            });
        VolumeInfo? target = null;
        try
        {
            target = PreferredPaths.Target();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        if (target is null)
            Row("Elige un segundo disco", "Hace falta para poder mover archivos fuera de C. Necesita 10 GB libres.", "Elegir", () => Go(new("Configuración inicial", 3)));
        else
        {
            var letter = HomeSummary.Letter(target);
            var large = (analysis?.LargestFiles ?? []).Where(f => MigrationService.Eligible(f.Path)).ToArray();
            if (large.Length > 0)
                Row("Tus archivos más grandes", $"{SizeText(large.Sum(f => f.Bytes))} · {(large.Length == 1 ? "1 archivo" : large.Length + " archivos")}",
                    "Mover a " + letter, () => MoveFiles(large.Select(f => f.Path).ToArray()));
            Row("Mover otros archivos", "Elige tú cuáles: fotos, videos, música o documentos.", "Elegir", PickAndMove);
            if (FoldersOnSystem(system))
                Row("Guardar siempre en " + letter, "Descargas, Documentos, Imágenes y otras carpetas nuevas irán a " + letter + ".", "Configurar",
                    () => Go(new("Descargas", 11)));
        }
        var programs = advice.Where(r => r.Action == SystemDiskAnalyzer.Move && r.Tool == "programas").ToArray();
        if (programs.Length > 0)
            Row("Programas que pueden cambiar de disco", $"{SizeText(programs.Sum(r => r.Bytes))} · hay que reinstalarlos", "Ver cuáles",
                () => Go(new("Detalles del disco C", 4, "disk")));
        page.Children.Add(rows);

        var links = new WrapPanel { Margin = new Thickness(-12, 6, 0, 0) };
        void Link(string label, Func<Task> action)
        {
            var link = new Button { Content = label, FontSize = 14, Padding = new Thickness(12, 7, 12, 7), Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0), Foreground = Brush("#2563EB") };
            link.Click += async (_, _) => { try { await action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
            links.Children.Add(link);
        }
        if (analysis is not null)
            Link("Analizar de nuevo", AnalyzeDisk);
        if (target is not null)
            Link("Ver o devolver lo movido", () => Go(new("Traslados", 7)));
        Link("Ver detalles", () => Go(new("Detalles del disco C", 4, "disk")));
        page.Children.Add(links);
    }
    private static string SizeText(long bytes) => bytes >= 1073741824 ? $"{bytes / 1073741824d:N1} GB" : bytes >= 1048576 ? $"{bytes / 1048576d:N0} MB" : "menos de 1 MB";
    private static bool FoldersOnSystem(VolumeInfo? system) => system is not null && DownloadService.Routes.Any(route =>
    {
        try
        {
            return DownloadService.Current(route.Name).StartsWith(system.Root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return false; }
    });
    private bool Ask(string title, string question) => MessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question,
        MessageBoxResult.No) == MessageBoxResult.Yes;
    private async Task AnalyzeDisk()
    {
        await RunDiagnostic("Buscando qué ocupa espacio…", async token =>
        {
            var progress = new Progress<string>(stage => { if (!token.IsCancellationRequested) ReportProgress(0, 0, stage); });
            var result = await Task.Run(() => SystemDiskAnalyzer.Analyze(token, progress, GamingSession.KnownGameOrRecordingRunning), token);
            status.Text = result.Partial ? "Análisis incompleto: se detuvo por un juego, una grabación o el tiempo máximo. Puedes repetirlo." : "Análisis listo.";
        }, deferDuringGaming: true);
        RefreshView();
    }
    private async Task EmptyBin(string root)
    {
        var bin = RecycleBin.Read(root);
        if (!Ask("Vaciar papelera", $"¿Borrar para siempre {bin.Items:N0} elementos ({SizeText(bin.Bytes)})?\n\nNo se podrán recuperar."))
            return;
        await RunDiagnostic("Vaciando la papelera…", _ =>
        {
            RecycleBin.Empty(root, new System.Windows.Interop.WindowInteropHelper(this).Handle);
            status.Text = RecycleBin.Read(root).Items == 0 ? $"Papelera vacía: {SizeText(bin.Bytes)}." : "Quedaron elementos en la papelera. Revísala en el Explorador.";
            return Task.CompletedTask;
        });
        RefreshView();
    }
    private async Task PickAndMove()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Elige los archivos que quieres mover", CheckFileExists = true, Multiselect = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Filter = "Archivos personales|*.jpg;*.jpeg;*.png;*.gif;*.webp;*.heic;*.bmp;*.tif;*.tiff;*.psd;*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.wmv;*.mpg;*.mpeg;*.mp3;*.wav;*.flac;*.m4a;*.ogg;*.aac;*.wma;*.pdf;*.docx;*.xlsx;*.pptx;*.doc;*.xls;*.ppt;*.txt;*.csv;*.rtf;*.odt;*.ods;*.epub;*.zip;*.7z;*.rar;*.iso;*.msi|Todos|*.*" };
        if (dialog.ShowDialog(this) == true)
            await MoveFiles(dialog.FileNames);
    }
    // Único camino para mover: revisa, pregunta una vez, copia, comprueba y retira el original.
    private async Task MoveFiles(string[] paths)
    {
        MigrationPlan[] plans = [];
        SkippedFile[] skipped = [];
        bool ready = false;
        await RunDiagnostic("Revisando archivos…", async token =>
        {
            (plans, skipped) = await Task.Run(() => MigrationService.PreviewMany(paths, token), token);
            ready = true;
            status.Text = "";
        });
        if (!ready)
            return;
        if (plans.Length == 0)
        {
            ShowPending("No se puede mover ninguno de esos archivos", skipped);
            return;
        }
        var folders = plans.Select(p => Path.GetDirectoryName(p.Destination)!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var names = plans.Take(6).Select(p => "•  " + Path.GetFileName(p.Source) + "  (" + SizeText(p.Bytes) + ")").ToList();
        if (plans.Length > 6)
            names.Add($"…y {plans.Length - 6} más");
        if (!Ask("Mover archivos", $"¿Mover {(plans.Length == 1 ? "este archivo" : $"estos {plans.Length} archivos")} ({SizeText(plans.Sum(p => p.Bytes))})?\n\n" +
            string.Join("\n", names) + "\n\nIrán a: " + string.Join(", ", folders.Take(3)) + (folders.Length > 3 ? "…" : "") +
            (skipped.Length > 0 ? $"\n\n{skipped.Length} no se pueden mover y se quedarán en su sitio." : "") +
            "\n\nCada archivo se copia y se comprueba antes de quitarlo de C. Podrás devolverlo después."))
        {
            status.Text = "No se movió nada.";
            return;
        }
        MoveReport? report = null;
        await RunDiagnostic("Moviendo archivos…", async token =>
        {
            var progress = new Progress<(int Done, int Total, string Name)>(p => { if (!token.IsCancellationRequested && report is null)
                ReportProgress(p.Done, p.Total, "Moviendo " + p.Name); });
            report = await Task.Run(() => MigrationService.MoveMany(plans, token, progress), CancellationToken.None);
        }, deferDuringGaming: true);
        if (report is null)
            return;
        RefreshView();
        status.Text = (report.Cancelled ? "Cancelado. " : "") + (report.Moved == 1 ? "1 archivo movido" : $"{report.Moved} archivos movidos") + $" · {SizeText(report.Bytes)} liberados en C.";
        var pending = skipped.Concat(report.Pending).ToArray();
        if (pending.Length > 0)
            ShowPending("Estos archivos se quedaron en su sitio", pending);
    }
    private void ShowPending(string title, SkippedFile[] files) => MessageBox.Show(this, title + ":\n\n" +
        string.Join("\n\n", files.Take(8).Select(f => "•  " + Path.GetFileName(f.Path) + "\n    " + f.Reason)) + (files.Length > 8 ? $"\n\n…y {files.Length - 8} más" : ""),
        "Archivos sin mover", MessageBoxButton.OK, MessageBoxImage.Information);
    // Vuelve a dibujar la pantalla sin perder el mensaje de resultado.
    private void RefreshView()
    {
        var message = status.Text;
        Render();
        status.Text = message;
    }
}
