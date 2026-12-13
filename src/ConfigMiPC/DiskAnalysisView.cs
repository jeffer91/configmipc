using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    // Disco C: one read-only analysis of the whole system drive with a list of
    // what to move to D, what to clean or optimize, what to review and what to
    // leave alone. Every action is done in the existing tools or in Windows.
    private void SystemDiskWorkspace()
    {
        var summary = new TextBox { IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Brush("#172033"), Margin = new Thickness(0, 0, 0, 6) };
        content.Children.Add(summary);
        // Created before the button: the analysis callback fills them.
        var grids = new List<(DataGrid Grid, string[] Actions, Expander Panel, string Header)>();
        var folders = MakeGrid(Array.Empty<DiskSize>(), [("Carpeta", "Path"), ("GB", "GB"), ("Archivos", "Files")]);
        var files = MakeGrid(Array.Empty<DiskSize>(), [("Archivo", "Path"), ("GB", "GB")]);
        AddAsyncButton("Analizar disco C (solo lectura)", async () =>
        {
            var progress = new Progress<string>(stage => ReportProgress(0, 0, stage));
            await RunDiagnostic("Analizando el disco C (solo lectura)...", async token =>
            {
                var result = await Task.Run(() => SystemDiskAnalyzer.Analyze(token, progress, GamingSession.KnownGameOrRecordingRunning), token);
                Show(result);
                status.Text = result.Partial
                    ? "Análisis parcial: se detuvo por un juego, OBS o el límite de tiempo. Repite el análisis para completarlo."
                    : $"Análisis completo en {result.Seconds:N0} s. Revisa las recomendaciones.";
            }, deferDuringGaming: true);
        });
        AddAsyncButton("Descargar informe TXT", SaveDiskReport);
        AddText("Lee solo nombres y tamaños; no abre, mueve ni borra nada. Cada acción se hace con la herramienta indicada. " +
            "Doble clic en una fila para abrir su herramienta.", 12);

        var groups = new (string Header, string[] Actions, string Hint)[]
        {
            ("Qué mover a D", [SystemDiskAnalyzer.Move], "Programas, juegos, carpetas personales y cachés que pueden vivir en D."),
            ("Qué limpiar u optimizar", [SystemDiskAnalyzer.Clean, SystemDiskAnalyzer.Optimize],
                "Temporales y archivos que Windows o cada programa pueden reducir de forma segura."),
            ("Revisar antes de decidir", [SystemDiskAnalyzer.Review], "Datos de aplicaciones y carpetas cuyo origen debes confirmar."),
            ("No tocar", [SystemDiskAnalyzer.Keep], "Windows y dependencias que deben quedarse en C.")
        };
        foreach (var (header, actions, hint) in groups)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) });
            var grid = RecommendationGrid();
            panel.Children.Add(grid);
            var tools = new WrapPanel();
            tools.Children.Add(DiskButton("Abrir herramienta de la fila", () => OpenRecommendation(grid.SelectedItem as DiskRecommendation)));
            tools.Children.Add(DiskButton("Mostrar en el Explorador", () => RevealPath((grid.SelectedItem as DiskRecommendation)?.Path)));
            panel.Children.Add(tools);
            var expander = new Expander { Header = header, Content = panel, Margin = new Thickness(0, 4, 0, 4) };
            content.Children.Add(expander);
            grids.Add((grid, actions, expander, header));
        }

        var foldersPanel = new StackPanel();
        folders.MouseDoubleClick += (_, _) => RevealPath((folders.SelectedItem as DiskSize)?.Path);
        foldersPanel.Children.Add(new TextBlock { Text = "Hasta tres niveles desde la raíz. Doble clic para abrir en el Explorador.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) });
        foldersPanel.Children.Add(folders);
        content.Children.Add(new Expander { Header = "Carpetas más grandes", Content = foldersPanel, Margin = new Thickness(0, 4, 0, 4) });

        var filesPanel = new StackPanel();
        files.MouseDoubleClick += (_, _) => RevealPath((files.SelectedItem as DiskSize)?.Path);
        filesPanel.Children.Add(new TextBlock { Text = "Archivos de 100 MB o más. Los tuyos se pueden mover con Archivos > Traslados.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) });
        filesPanel.Children.Add(files);
        filesPanel.Children.Add(DiskButton("Ir a Traslados", () => NavigateRoute(new("Traslados", 7))));
        content.Children.Add(new Expander { Header = "Archivos más grandes", Content = filesPanel, Margin = new Thickness(0, 4, 0, 4) });

        AddButton("Abrir almacenamiento de Windows", () => WindowsQuery.Open("ms-settings:storagesense"));

        void Show(SystemDiskAnalysis? analysis)
        {
            var volume = VolumeService.Read().FirstOrDefault(v => v.IsSystem);
            summary.Text = Summary(volume, analysis);
            foreach (var (grid, actions, expander, header) in grids)
            {
                var rows = analysis?.Recommendations.Where(r => actions.Contains(r.Action)).ToArray() ?? [];
                grid.ItemsSource = rows;
                var gb = rows.Sum(r => r.Bytes) / 1073741824d;
                expander.Header = rows.Length == 0 ? header : $"{header} · {rows.Length} · {gb:N1} GB";
            }
            folders.ItemsSource = analysis?.LargestFolders ?? [];
            files.ItemsSource = analysis?.LargestFiles ?? [];
            if (analysis is not null && grids.Count > 0 && grids[0].Grid.Items.Count > 0)
                grids[0].Panel.IsExpanded = true;
        }
        SystemDiskAnalysis? last = null;
        try
        {
            last = SystemDiskAnalyzer.Last();
        }
        catch (Exception ex) { status.Text = "No se pudo leer el análisis anterior: " + ex.Message; }
        Show(last);
    }

    private async Task SaveDiskReport()
    {
        var analysis = SystemDiskAnalyzer.Last();
        if (analysis is null)
        {
            status.Text = "Primero pulsa «Analizar disco C»; el informe se arma con el último análisis.";
            return;
        }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Informe de texto (*.txt)|*.txt", DefaultExt = ".txt", AddExtension = true,
            FileName = $"ConfigMiPC_DiscoC_{analysis.Date.LocalDateTime:yyyy-MM-dd_HHmm}.txt" };
        if (dialog.ShowDialog(this) != true)
            return;
        var report = SystemDiskAnalyzer.Report(analysis, VolumeService.Read().FirstOrDefault(v => v.IsSystem));
        await File.WriteAllTextAsync(dialog.FileName, report, new System.Text.UTF8Encoding(true));
        status.Text = "Informe guardado: " + dialog.FileName;
    }

    private static string Summary(VolumeInfo? volume, SystemDiskAnalysis? analysis)
    {
        const double GiB = 1073741824d;
        if (volume is null || volume.TotalBytes <= 0)
            return "No se pudo leer la unidad del sistema.";
        var freePercent = 100d * volume.FreeBytes / volume.TotalBytes;
        var shortfall = SystemDiskAnalyzer.GoalShortfall(volume.FreeBytes, volume.TotalBytes);
        var text = $"{volume.Root} · {volume.TotalBytes / GiB:N0} GB en total · {volume.FreeBytes / GiB:N1} GB libres ({freePercent:N0} %) · " +
            $"estado {SystemStorageReview.Level(volume.FreeBytes, volume.TotalBytes)}.\n" +
            (shortfall > 0 ? $"Meta: 40 % libre. Faltan {shortfall / GiB:N1} GB." : "Meta de 40 % libre cumplida.");
        if (analysis is null)
            return text + "\nAún no hay análisis. Pulsa «Analizar disco C» (puede tardar unos minutos la primera vez).";
        var recoverable = analysis.RecoverableBytes;
        text += $"\nÚltimo análisis: {analysis.Date:g} · {analysis.MeasuredBytes / GiB:N1} GB en {analysis.Files:N0} archivos" +
            (analysis.Partial ? " · PARCIAL" : "") + (analysis.Skipped > 0 ? $" · {analysis.Skipped:N0} carpetas sin acceso" : "") + ".";
        text += $"\nMover, limpiar y optimizar lo recomendado liberaría hasta {recoverable / GiB:N1} GB" +
            (shortfall <= 0 ? "." : recoverable >= shortfall ? " · suficiente para la meta."
                : $" · aún faltarían {(shortfall - recoverable) / GiB:N1} GB.");
        return text;
    }

    private DataGrid RecommendationGrid()
    {
        var grid = new DataGrid { ItemsSource = Array.Empty<DiskRecommendation>(), IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false,
            MaxHeight = 360, Margin = new Thickness(0, 6, 0, 6), HeadersVisibility = DataGridHeadersVisibility.Column,
            SelectionMode = DataGridSelectionMode.Single };
        var wrap = new Style(typeof(TextBlock));
        wrap.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        grid.Columns.Add(new DataGridTextColumn { Header = "Qué", Binding = new Binding("Title"), Width = 200, ElementStyle = wrap });
        grid.Columns.Add(new DataGridTextColumn { Header = "GB", Binding = new Binding("GB") });
        grid.Columns.Add(new DataGridTextColumn { Header = "Cómo", Binding = new Binding("How"), Width = 380, ElementStyle = wrap });
        grid.Columns.Add(new DataGridTextColumn { Header = "Ruta", Binding = new Binding("Path") });
        grid.MouseDoubleClick += (_, _) => OpenRecommendation(grid.SelectedItem as DiskRecommendation);
        return grid;
    }

    private Button DiskButton(string label, Action action)
    {
        var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 2, 8, 6) };
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        return button;
    }

    private void OpenRecommendation(DiskRecommendation? item)
    {
        if (item is null)
        {
            status.Text = "Selecciona una fila.";
            return;
        }
        switch (item.Tool)
        {
            case "traslados":
                NavigateRoute(new("Traslados", 7));
                break;
            case "carpetas":
                NavigateRoute(new("Descargas", 11));
                break;
            case "caches":
                NavigateRoute(new("Cachés", 12));
                break;
            case "limpieza":
                NavigateRoute(new("Limpieza", 13));
                break;
            case "programas":
                NavigateRoute(new("Ubicación de programas", 10));
                break;
            case "windows-storage":
                WindowsQuery.Open("ms-settings:storagesense");
                break;
            case "apps-windows":
                WindowsQuery.Open("ms-settings:appsfeatures");
                break;
            case "memoria-virtual":
                Process.Start(new ProcessStartInfo("SystemPropertiesPerformance.exe") { UseShellExecute = true });
                break;
            case "papelera":
                Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
                break;
            default:
                status.Text = item.Title + ": " + item.How;
                break;
        }
    }

    private void RevealPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            status.Text = "Selecciona una fila.";
            return;
        }
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        else if (Directory.Exists(path))
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        else
            status.Text = "La ruta ya no existe o no es accesible: " + path;
    }
}
