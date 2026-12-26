using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Core;
namespace ConfigMiPC;

public sealed partial class MainWindow : Window
{
    private string? renderError;
    private bool externalOperation;
    private int renderedIndex = -1, requestedIndex = -1;
    private bool restoringSelection, refreshDeferred;
    private string guardianSection = "", resultPage = "";
    private NavigationRoute? deferredRoute;
    private bool choosingRoute;
    private readonly Dictionary<string, Button> areaButtons = new();
    private bool OperationActive => diagnostic is not null || externalOperation;
    private readonly StackPanel content = new() { Margin = new Thickness(10, 6, 10, 6) };
    private readonly ListBox menu = new() { BorderThickness = new Thickness(0), Padding = new Thickness(8), DisplayMemberPath = "Label" };
    private readonly TextBox status = new() { IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
        Margin = new Thickness(12, 4, 12, 4), TextWrapping = TextWrapping.Wrap };
    public MainWindow()
    {
        Title = "ConfigMiPC · Centro de control" + (BuildChannel.IsDevelopment ? " (desarrollo)" : "");
        Width = 1140;
        Height = 760;
        MinWidth = 850;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush("#F8FAFC");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        ApplyLightStyles();
        var root = new DockPanel();
        var header = new DockPanel { Background = Brush("#FFFFFF"), LastChildFill = true, Margin = new Thickness(0) };
        updateNotice.HorizontalAlignment = HorizontalAlignment.Right;
        updateNotice.VerticalAlignment = VerticalAlignment.Center;
        updateNotice.Margin = new Thickness(8, 8, 16, 8);
        updateNotice.BorderThickness = new Thickness(0);
        updateNotice.Foreground = Brush("#64748B");
        DockPanel.SetDock(updateNotice, Dock.Right);
        header.Children.Add(updateNotice);
        var logo = new Image { Width = 26, Height = 26, Margin = new Thickness(20, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        if (typeof(MainWindow).Assembly.GetManifestResourceStream("ConfigMiPC.icono.ico") is { } picture)
            using (picture)
            {
                var frames = new System.Windows.Media.Imaging.IconBitmapDecoder(picture, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
                logo.Source = frames.OrderByDescending(f => f.PixelWidth).First();
                Icon = logo.Source;
            }
        header.Children.Add(logo);
        header.Children.Add(new TextBlock { Text = "ConfigMiPC", Foreground = Brush("#172033"), FontSize = 17,
FontWeight = FontWeights.SemiBold, Padding = new Thickness(10, 8, 4, 8), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis });
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        ConfigureUpdates();
        // La barra inferior solo aparece cuando hay algo que decir.
        status.Visibility = Visibility.Collapsed;
        status.TextChanged += (_, _) => status.Visibility = string.IsNullOrWhiteSpace(status.Text) || quietProgress && status.Text == stepsTitle ? Visibility.Collapsed : Visibility.Visible;
        var footer = new StackPanel();
        footer.Children.Add(operationProgress);
        footer.Children.Add(operationTime);
        cancelProgress.Click += (_, _) => { CancelDiagnostic(); status.Text = "Cancelación solicitada; espera a que termine la operación actual."; };
        footer.Children.Add(cancelProgress);
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var navigation = new DockPanel { Width = 176, Background = Brush("#FFFFFF"), LastChildFill = false };
        foreach (var area in NavigationLayout.Areas)
        {
            var navLabel = new StackPanel { Orientation = Orientation.Horizontal };
            var glyph = area.Label switch
            {
                "Inicio" => "\uE80F",
                "Espacio" => "\uEDA2",
                "Programas" => "\uE71D",
                "Juegos" => "\uE7FC",
                _ => "\uE713"
            };
            navLabel.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16,
                Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            navLabel.Children.Add(new TextBlock { Text = area.Label, VerticalAlignment = VerticalAlignment.Center });
            var nav = new Button { Content = navLabel, HorizontalContentAlignment = HorizontalAlignment.Left, FontSize = 14, MinHeight = 42,
                Margin = new Thickness(12, 3, 12, 3), Padding = new Thickness(12, 6, 8, 6), BorderThickness = new Thickness(0) };
            nav.Click += (_, _) => NavigateRoute(area.Routes[0]);
            areaButtons.Add(area.Label, nav);
            DockPanel.SetDock(nav, area.Label == "Ajustes" ? Dock.Bottom : Dock.Top);
            navigation.Children.Add(nav);
        }
        DockPanel.SetDock(navigation, Dock.Left);
        root.Children.Add(navigation);
        menu.ItemsSource = ModuleCatalog.All;
        menu.SelectionChanged += (_, _) =>
        {
            if (!choosingRoute && !restoringSelection && menu.SelectedIndex != renderedIndex)
            {
                if (OperationActive)
                {
                    requestedIndex = menu.SelectedIndex;
                    deferredRoute = null;
                }
                else
                    guardianSection = "";
            }
            Render();
        };
        workspaceScroll.Content = content;
        previewScroll.Content = previewPanel;
        var workspaceHost = new Grid();
        workspaceHost.Children.Add(workspaceScroll);
        workspaceHost.Children.Add(previewScroll);
        root.Children.Add(workspaceHost);
        Closing += async (_, e) => { if (diagnostic is not null || externalOperation) { e.Cancel = true;
status.Text = "Hay una operación activa. Cancela la consulta o termina el instalador antes de cerrar."; return;
            } if (continuous.IsRunning) { e.Cancel = true; await continuous.StopAsync(); Close(); } };
        Closed += (_, _) => { CancelDiagnostic(); dashboardTimer?.Stop(); StopGameMode(); };
        Loaded += (_, _) => StartGameMode();
        Content = root;
        menu.SelectedIndex = 0;
    }
    private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    private void AddText(string text, int size = 14, bool bold = false)
    {
        content.Children.Add(new TextBox
        {
            Text = text,
            IsReadOnly = true,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("#172033"),
            Margin = new Thickness(0, 0, 0, 12)
        });
    }
    private void AddButton(string label, Action action)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 8, 0, 12) };
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message; } };
        content.Children.Add(button);
    }
    private void AddAsyncButton(string label, Func<Task> action)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 8, 0, 12) };
        button.Click += async (_, _) => { if (OperationActive) { status.Text = "Ya hay una operación activa; revisa la barra inferior."; return;
} button.IsEnabled = false; try { await action(); } catch (Exception ex) { status.Text = "No completado: " + ex.Message;
            } finally { button.IsEnabled = true; } };
        content.Children.Add(button);
    }
    private void AddMutationButton(string label, Action action) => AddAsyncButton(label, () => RunDiagnostic(label, token =>
        { token.ThrowIfCancellationRequested(); action(); return Task.CompletedTask; }));
    private void VerifyUpdateHeader()
    {
        if (updateNotice.Parent is not DockPanel header || Content is not DockPanel root || root.Children.Count == 0 ||
!ReferenceEquals(root.Children[0], header) || DockPanel.GetDock(header) != Dock.Top || DockPanel.GetDock(updateNotice) != Dock.Right ||
            updateNotice.Visibility != Visibility.Visible || updateNotice.HorizontalAlignment != HorizontalAlignment.Right)
            throw new InvalidOperationException("El actualizador debe permanecer visible en la cabecera superior derecha.");
    }
    // Solo para la CI: guarda una imagen de Inicio si se indica la ruta. No abre la ventana.
    private void SaveScreenshot(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("CONFIGMIPC_CAPTURE");
        if (string.IsNullOrWhiteSpace(path) || Content is not FrameworkElement root)
            return;
        var size = new Size(1140, 720);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var back = new DrawingVisual();
        using (var context = back.RenderOpen())
            context.DrawRectangle(Background, null, new Rect(size));
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(1140, 720, 96, 96, PixelFormats.Pbgra32);
        image.Render(back);
        image.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
        root.InvalidateMeasure();
    }
    internal void VerifyNavigation()
    {
        VerifyUpdateHeader();
        foreach (var area in NavigationLayout.Areas)
            foreach (var route in area.Routes)
            {
                NavigateRoute(route);
                VerifyUpdateHeader();
                if (renderError is not null)
                    throw new InvalidOperationException($"{area.Label} / {route.Label}: {renderError}");
                if (route.Module is 4 or 10 && !IsSimple(route.Module, route.Section) || route.Module == 1 && route.Section == "details")
                {
                    var sections = content.Children.OfType<Expander>().ToArray();
                    var minimum = route.Module == 10 ? 2 : 1;
                    if (sections.Length < minimum)
                        throw new InvalidOperationException("Secciones desplegables ausentes: " + route.Label);
                    foreach (var section in sections)
                    {
                        section.IsExpanded = true;
                        if (renderError is not null)
                            throw new InvalidOperationException($"{route.Label} / {section.Header}: {renderError}");
                        if (section.Content is not Panel panel || panel.Children.Count == 0)
                            throw new InvalidOperationException("Sección sin contenido: " + section.Header);
                        section.IsExpanded = false;
                    }
                }
            }
        NavigateRoute(new("Resumen", 1));
        content.Measure(new Size(680, double.PositiveInfinity));
        if (content.DesiredSize.Height > 470)
            throw new InvalidOperationException("Resumen demasiado alto para una ventana compacta: " + content.DesiredSize.Height);
        SaveScreenshot();
        var original = content.Children.Cast<UIElement>().ToArray();
        var index = renderedIndex;
        externalOperation = true;
        try
        {
            foreach (var area in NavigationLayout.Areas)
            {
                NavigateRoute(area.Routes[0]);
                VerifyUpdateHeader();
                if (!PreviewVisible || renderedIndex != index || !original.SequenceEqual(content.Children.Cast<UIElement>()))
                    throw new InvalidOperationException("La consulta alteró la pantalla de la operación.");
            }
            CloseOperationPreview();
            if (PreviewVisible)
                throw new InvalidOperationException("No se recuperó la vista original.");
        }
        finally { externalOperation = false; CloseOperationPreview(); }
    }
    private void NavigateRoute(NavigationRoute route)
    {
        if (OperationActive)
        {
            ShowOperationPreview(route);
            return;
        }
        if (PreviewVisible)
            CloseOperationPreview();
        choosingRoute = true;
        try
        {
            guardianSection = route.Module is 1 or 4 or 5 or 10 or 15 or 21 or 24 ? route.Section : "";
            if (menu.SelectedIndex == route.Module - 1)
                Render();
            else
                menu.SelectedIndex = route.Module - 1;
        }
        finally { choosingRoute = false; }
    }
    private void AddWorkspaceNavigation(int module, DockPanel heading)
    {
        var area = NavigationLayout.AreaFor(module, guardianSection);
        HighlightArea(area);
        if (area.Routes.Length < 2)
            return;
        var selector = new ComboBox { ItemsSource = area.Routes, DisplayMemberPath = "Label", SelectedItem = area.Routes.FirstOrDefault(r =>
r.Module == module && r.Section == guardianSection), MinWidth = 220, MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(selector, "Herramientas de " + area.Label);
        selector.SelectionChanged += (_, _) => { if (selector.SelectedItem is NavigationRoute route) NavigateRoute(route); };
        DockPanel.SetDock(selector, Dock.Right);
        heading.Children.Add(selector);
    }
    private static bool IsSimple(int module, string section) => (module, section) is (1, "") or (4, "analysis") or (5, "games") or (10, "start") or (24, "simple") or (21, "simple");
    private void Render()
    {
        if (restoringSelection)
            return;
        if (OperationActive && renderedIndex >= 0)
        {
            if (menu.SelectedIndex != renderedIndex)
            {
                requestedIndex = menu.SelectedIndex;
                restoringSelection = true;
                try
                {
                    menu.SelectedIndex = renderedIndex;
                }
                finally { restoringSelection = false; }
                status.Text = "Cambio de pantalla pendiente; la operación actual continúa. Puedes cancelarla desde la barra inferior.";
            }
            else
                refreshDeferred = true;
            return;
        }
        if (menu.SelectedItem is not ModuleDefinition module)
            return;
        renderedIndex = menu.SelectedIndex;
        renderError = null;
        dashboardTimer?.Stop();
        refreshHome = null;
        if (module.Id + guardianSection != resultPage)
        {
            resultPage = module.Id + guardianSection;
            homeResult = null;
            steps.Clear();
        }
        problemBoxes.Clear();
        content.Children.Clear();
        if (IsSimple(module.Id, guardianSection))
        {
            // Pantallas sencillas: sin selector ni encabezado técnico.
            HighlightArea(NavigationLayout.AreaFor(module.Id, guardianSection));
            try
            {
                switch (module.Id)
                {
                    case 1:
                        HomeView();
                        break;
                    case 4:
                        SpaceView();
                        break;
                    case 5:
                        GamesView();
                        break;
                    case 10:
                        StartupHomeView();
                        break;
                    case 21:
                        DoneView();
                        break;
                    default:
                        SimpleSettingsView();
                        break;
                }
            }
            catch (Exception ex) { renderError = ex.Message; AddText("No se pudo leer el estado: " + ex.Message); }
            return;
        }
        var route = NavigationLayout.AreaFor(module.Id, guardianSection).Routes.FirstOrDefault(r => r.Module == module.Id && r.Section == guardianSection);
        var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
        var label = new TextBox { Text = route?.Label ?? module.Title, IsReadOnly = true, FontSize = 18, FontWeight = FontWeights.SemiBold,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        AddWorkspaceNavigation(module.Id, heading);
        heading.Children.Add(label);
        content.Children.Add(heading);
        if (module.Id != 1 && (module.Id is not (4 or 5) || guardianSection == ""))
            AddText(module.Scope);
        try
        {
            switch (module.Id)
            {
                case 1:
                    if (guardianSection == "details")
                        DetailedOverviewDashboard();
                    else
                        CompactDashboard();
                    break;
                case 2:
                    Hardware();
                    break;
                case 5:
                    switch (guardianSection)
                    {
                        case "gaming":
                            GamingWorkspace();
                            break;
                        case "performance":
                            PerformanceWorkspace();
                            break;
                        case "startup":
                            StartupWorkspace();
                            break;
                        case "habits":
                            HabitsWorkspace();
                            break;
                        case "programs":
                            ProgramReviewWorkspace();
                            break;
                        case "alerts":
                            RecommendationWorkspace();
                            break;
                        default:
                            GuardianView();
                            break;
                    }
                    break;
                case 6:
                    Audit();
                    break;
                case 7:
                    MigrationView();
                    break;
                case 8:
                    RulesView();
                    break;
                case 9:
                    ExceptionsView();
                    break;
                case 10:
                    ProgramsView();
                    break;
                case 11:
                    DownloadsView();
                    break;
                case 12:
                    CacheView();
                    break;
                case 13:
                    CleanupView();
                    break;
                case 14:
                    DuplicatesView();
                    break;
                case 15:
                    if (guardianSection == "limits")
                        OptimizationWorkspace();
                    else if (guardianSection == "queries")
                        AdditionalPerformanceQueries();
                    else
                        PerformanceView();
                    break;
                case 16:
                    ProfilesView();
                    break;
                case 17:
                    StartupView();
                    break;
                case 18:
                    DriversView();
                    break;
                case 19:
                    SecurityView();
                    break;
                case 20:
                    BackupView();
                    break;
                case 21:
                    HistoryView();
                    break;
                case 23:
                    UpdateView();
                    break;
                case 24:
                    SettingsView();
                    break;
                case 22:
                    MigrationRecoveryView();
                    break;
                case 3:
                    TargetSelector();
                    SetupView();
                    break;
                case 4:
                    if (guardianSection == "disk")
                        SystemDiskWorkspace();
                    else
                        Storage();
                    break;
                default:
                    AddText("Pendiente de implementación", 19, true);
                    AddText("La navegación está preparada. Este módulo aún no ejecuta operaciones.");
                    break;
            }
        }
        catch (Exception ex) { renderError = ex.Message; AddText("No se pudo leer el estado: " + ex.Message); }
    }
    private void ApplyDeferredNavigation()
    {
        if (OperationActive)
            return;
        if (PreviewVisible)
            CloseOperationPreview();
        var route = deferredRoute;
        deferredRoute = null;
        var next = requestedIndex;
        requestedIndex = -1;
        bool refresh = refreshDeferred;
        refreshDeferred = false;
        if (route is not null)
        {
            NavigateRoute(route);
            return;
        }
        if (next >= 0 && next != menu.SelectedIndex)
            menu.SelectedIndex = next;
        else if (refresh)
            Render();
    }

    private void Storage()
    {
        var grid = new DataGrid { ItemsSource = VolumeService.Read(), IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column };
        foreach (var (title, path) in new[] { ("Unidad", "Root"), ("Etiqueta", "Label"), ("Formato", "Format"), ("Capacidad (GB)", "TotalGB"),
            ("Libre (GB)", "FreeGB"), ("Sistema", "IsSystem") })
            grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = new System.Windows.Data.Binding(path) });
        content.Children.Add(grid);
        AddText("Solo se muestran unidades locales fijas y disponibles.");
        AddText("Reserva objetivo del disco del sistema: 40 % libre. Unidad secundaria preferida para contenido compatible; Windows y dependencias conservan sus rutas.");
        var report = new TextBox { IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap };
        content.Children.Add(report);
        var scopes = MakeGrid(Array.Empty<ConfigMiPC.Modules.StorageScopeResult>(), [("Categoría", "Category"), ("Ruta", "Path"),
            ("GiB lógicos observados", "GB"), ("Ocultos observados", "Hidden"), ("Omitidos", "Skipped"), ("Parcial", "Partial")]);
        scopes.MaxHeight = 320;
        content.Children.Add(scopes);
        void Show(ConfigMiPC.Modules.SystemStorageSnapshot? r)
        {
            scopes.ItemsSource = r?.Rows ?? [];
            report.Text = r is null ? "Sin auditoría de ocupación." : $"Captura {r.Date:g} · {(r.Partial ? "Parcial" : "Alcance revisado")} · tamaños lógicos, no espacio recuperable. Ocultos no implican malware.";
        }
        AddAsyncButton("Analizar ocupación de C (solo lectura)", async () => await RunDiagnostic("Revisando metadatos del disco del sistema...",
async token => Show(await Task.Run(() => ConfigMiPC.Modules.SystemStorageReview.Capture(token,
            ConfigMiPC.Modules.GamingSession.KnownGameOrRecordingRunning), token)), deferDuringGaming: true));
        AddButton("Abrir almacenamiento de Windows", () => WindowsQuery.Open("ms-settings:storagesense"));
        AddButton("Abrir Seguridad de Windows", () => WindowsQuery.Open("windowsdefender:"));
        Show(ConfigMiPC.Modules.SystemStorageReview.Last());
        AddText("Crecimiento por carpeta", 18, true);
        AddText("Selecciona una carpeta del sistema para medir sus elementos inmediatos, incluidos los ocultos. Repite la misma revisión para comparar tamaños lógicos. Los archivos activos pueden cambiar durante la lectura; no es un rastreador de escrituras.");
        var folders = new ComboBox { MinWidth = 260, MaxWidth = 550, HorizontalAlignment = HorizontalAlignment.Left };
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        var rootOptions = new[] { systemRoot, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
Path.GetTempPath() }.Where(x => !string.IsNullOrWhiteSpace(x) && string.Equals(Path.GetPathRoot(x), systemRoot,
            StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        folders.ItemsSource = rootOptions;
        folders.SelectedIndex = 0;
        content.Children.Add(folders);
        var growthStatus = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent };
        content.Children.Add(growthStatus);
        var growthGrid = MakeGrid(Array.Empty<ConfigMiPC.Modules.FolderGrowthRow>(), [("Ruta", "Path"), ("GiB lógicos", "GiB"), ("Ocultos",
            "Hidden"), ("Medición", "Completeness"), ("Cambio", "Change"), ("Indicio de asociación", "Association")]);
        growthGrid.MaxHeight = 340;
        content.Children.Add(growthGrid);
        void ShowGrowth(ConfigMiPC.Modules.FolderGrowthSnapshot? capture)
        {
            var previous = capture is null ? null : ConfigMiPC.Modules.FolderGrowthReview.Previous(capture);
            growthGrid.ItemsSource = capture is null ? Array.Empty<ConfigMiPC.Modules.FolderGrowthRow>() : ConfigMiPC.Modules.FolderGrowthReview.Rows(capture,
                previous);
            growthStatus.Text = capture is null ? "Sin medición para esta carpeta." : $"Captura: {capture.Date:g} · base: {previous?.Date.ToString("g") ?? "sin captura comparable"} · {(capture.Partial ? "Lista de elementos parcial" : "Lista de elementos revisada")}. Solo se comparan filas completas de listas completas. No es espacio físico recuperable.";
        }
        void LatestGrowth()
        {
            var selected = folders.SelectedItem as string;
            ShowGrowth(ConfigMiPC.Modules.FolderGrowthReview.History().FirstOrDefault(x => string.Equals(x.Root,
                ConfigMiPC.Modules.ProgramLocations.LocalPath(selected), StringComparison.OrdinalIgnoreCase)));
        }
        folders.SelectionChanged += (_, _) => LatestGrowth();
        LatestGrowth();
        AddButton("Elegir otra carpeta del disco del sistema", () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Seleccionar carpeta para medición" };
            if (dialog.ShowDialog(this) != true)
                return;
            var selected = ConfigMiPC.Modules.ProgramLocations.LocalPath(dialog.FolderName);
            if (selected is null || !string.Equals(Path.GetPathRoot(selected), systemRoot, StringComparison.OrdinalIgnoreCase))
            {
                status.Text = "Selecciona una carpeta de la unidad del sistema.";
                return;
            }
            if (!rootOptions.Contains(selected, StringComparer.OrdinalIgnoreCase))
            {
                rootOptions.Add(selected);
                folders.Items.Refresh();
            }
            folders.SelectedItem = selected;
        });
        AddAsyncButton("Medir carpetas y comparar", async () =>
        {
            if (folders.SelectedItem is not string selected)
                return;
            await RunDiagnostic("Midiendo carpetas por metadatos...", async token => ShowGrowth(await Task.Run(() =>
ConfigMiPC.Modules.FolderGrowthReview.Capture(selected, token, ConfigMiPC.Modules.GamingSession.KnownGameOrRecordingRunning), token)),
                deferDuringGaming: true);
        });
        var anomalyPanel = new Expander { Header = "Cambios y carpetas desconocidas", Margin = new Thickness(0, 6, 0, 6) };
        content.Children.Add(anomalyPanel);
        var anomalyContent = new StackPanel();
        anomalyPanel.Content = anomalyContent;
        bool anomalyBuilt = false;
        anomalyPanel.Expanded += (_, _) =>
        {
            if (anomalyBuilt)
                return;
            anomalyBuilt = true;
            int start = content.Children.Count;
            try
            {
                StorageAnomalyWorkspace();
            }
            catch (Exception ex) { renderError = ex.Message; AddText("No se pudo consultar: " + ex.Message); }
            finally { while (content.Children.Count > start) { var child = content.Children[start]; content.Children.RemoveAt(start);
                anomalyContent.Children.Add(child); } }
        };
        if (openStorageAnomalies)
        {
            openStorageAnomalies = false;
            anomalyPanel.IsExpanded = true;
        }
        AddStorageHistory();
        AddButton("Actualizar", Render);
    }
    private void TargetSelector()
    {
        var candidates = VolumeService.Read().Where(v => v.Eligible && v.Format == "NTFS").ToArray();
        TargetPreference? saved = null;
        try
        {
            saved = PreferenceStore.Load();
        }
        catch (Exception ex) { AddText("Preferencia no legible: " + ex.Message); }
        var current = saved is null ? null : candidates.FirstOrDefault(v => VolumeService.Matches(v, saved));
        if (saved is not null && current is null)
            AddText("La unidad guardada ya no está disponible o cambió de identidad. Selecciona una unidad nuevamente.");
        AddText("Selecciona una unidad local NTFS distinta de Windows, con al menos 10 GB libres.");
        var picker = new ComboBox { ItemsSource = candidates, DisplayMemberPath = "Display", SelectedItem = current, Margin = new Thickness(0, 0,
            0, 12), MaxWidth = 530, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 300 };
        content.Children.Add(picker);
        if (candidates.Length == 0)
            AddText("No hay destinos compatibles disponibles. No se realizará ninguna acción.");
        if (candidates.Length == 0)
            AddButton("Abrir Administración de discos (configurar unidad secundaria)", () =>
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("diskmgmt.msc") { UseShellExecute = true }));
        AddMutationButton("Guardar unidad preferida", () =>
        {
            if (picker.SelectedItem is not VolumeInfo selected || selected.Serial is null)
            {
                status.Text = "Selecciona una unidad válida.";
                return;
            }
            var p = new TargetPreference(selected.Root, selected.Serial, ConfigMiPC.Modules.MigrationNative.VolumeId(selected.Root));
            if (!VolumeService.Read().Any(v => VolumeService.Matches(v, p)))
            {
                status.Text = "La unidad cambió o ya no es elegible.";
                return;
            }
            PreferenceStore.Save(p);
            status.Text = "Preferencia guardada: " + p.Root + ". No se han trasladado archivos.";
        });
        AddText("Guarda primero la unidad preferida; a continuación revisa el asistente de configuración.");
        AddButton("Volver a detectar unidades", Render);
    }
}
