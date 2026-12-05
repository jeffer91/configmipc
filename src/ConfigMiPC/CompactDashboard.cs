using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private readonly ContinuousMonitor continuous = new();
    private DispatcherTimer? dashboardTimer;
    private bool darkDashboard;
    private Brush Dash(string light, string dark) => Brush(darkDashboard ? dark : light);
    private void ToggleDashboardTheme()
    {
        if (OperationActive)
        {
            status.Text = "Termina la operación antes de cambiar el tema.";
            return;
        }
        darkDashboard = !darkDashboard;
        try
        {
            LocalDatabase.Default.Write("dashboard-dark", darkDashboard);
        }
        catch { }
        NavigateRoute(new("Resumen", 1));
    }
    private bool themeRead;
    private void CompactDashboard()
    {
        if (!themeRead)
        {
            themeRead = true;
            try
            {
                darkDashboard = LocalDatabase.Default.Read<bool>("dashboard-dark");
            }
            catch { }
        }
        Brush fg = Dash("#172033", "#E2E8F0"), muted = Dash("#64748B", "#A8B5C8"), surface = Dash("#FFFFFF", "#202C3D"), border = Dash("#DCE3EC", "#39475B");
        var shell = new StackPanel { Background = Dash("#F3F6FA", "#111827") };
        content.Children.Add(shell);
        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
        var stamp = new TextBlock { FontSize = 11, Foreground = muted, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
        header.Children.Add(stamp);
        shell.Children.Add(header);
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4,
            ToolTip = "Verde: normal observado · Rojo: problema por revisar · Neutro: sin evidencia suficiente." };
        shell.Children.Add(cards);
        var fields = new Dictionary<string, (TextBlock Value, TextBlock State)>();
        foreach (var name in new[] { "CPU", "RAM", "Disco C", "Disco D", "GPU NVIDIA", "GPU Intel", "CPU GHz", "Restricciones" })
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = name, FontSize = 11, Foreground = muted };
            grid.Children.Add(label);
            var value = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = fg, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(value, 1);
            grid.Children.Add(value);
            var state = new TextBlock { FontSize = 10, Foreground = muted, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(state, 2);
            grid.Children.Add(state);
            var tile = new Border { Height = 62, Background = surface, BorderBrush = border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 4), Child = grid };
            cards.Children.Add(tile);
            fields[name] = (value, state);
        }
        // RC14: una sola línea de optimización inteligente bajo las tarjetas.
        var optimizationRow = new DockPanel { Margin = new Thickness(0, 0, 4, 2), LastChildFill = true };
        var optimizationTile = new Border { Background = surface, BorderBrush = border, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 2, 4, 2), Margin = new Thickness(0, 0, 4, 2), Child = optimizationRow };
        shell.Children.Add(optimizationTile);
        var optimizeButton = new Button { Content = "Optimizar todo", FontSize = 11, MinHeight = 22, Padding = new Thickness(9, 1, 9, 1),
            Margin = new Thickness(4, 0, 0, 0), Background = Brush("#1D4ED8"), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
        var optimizeDetails = new Button { Content = "Ver", FontSize = 11, MinHeight = 22, Padding = new Thickness(9, 1, 9, 1),
            Margin = new Thickness(4, 0, 0, 0), ToolTip = "Ajustes comprobados, permisos y restauración" };
        DockPanel.SetDock(optimizeDetails, Dock.Right);
        optimizationRow.Children.Add(optimizeDetails);
        DockPanel.SetDock(optimizeButton, Dock.Right);
        optimizationRow.Children.Add(optimizeButton);
        var optimizationText = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = muted };
        optimizationRow.Children.Add(optimizationText);
        int optimizationAge = 0;
        void RefreshOptimization()
        {
            optimizationAge = 0;
            try
            {
                var o = OptimizationRuntime.Default.Summary();
                string mark = o.Fix > 0 ? "✕" : o.Correct > 0 ? "✓" : "•";
                optimizationText.Text = $"{mark} Optimización · {o.Text} · automática: {(o.Automatic ? "activa" : "no")}" +
                    (o.ActiveChanges > 0 ? $" · {o.ActiveChanges} restaurables" : "");
                optimizationText.Foreground = o.Fix > 0 ? Dash("#B91C1C", "#F87171") : o.Correct > 0 ? Dash("#15803D", "#4ADE80") : muted;
                optimizationText.ToolTip = o.LastRun is { } last ? $"Última ejecución {last.LocalDateTime:g}: {o.LastResult}" : "Sin ejecuciones todavía.";
            }
            catch (Exception ex) { optimizationText.Text = "• Optimización · no se pudo leer la energía"; optimizationText.ToolTip = ex.Message;
                optimizationText.Foreground = muted; }
        }
        optimizeButton.Click += async (_, _) => { try { await OptimizeAll(RefreshOptimization); } catch (Exception ex) { status.Text = ex.Message; } };
        optimizeDetails.Click += (_, _) => NavigateRoute(new("Optimización inteligente", 15, "limits"));
        MigrateOptimizationRecords();
        RefreshOptimization();
        var monitorBar = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        shell.Children.Add(monitorBar);
        Button ActionButton(Panel parent, string label, Action action)
        {
            var b = new Button { Content = label, Margin = new Thickness(0, 0, 4, 3), Padding = new Thickness(7, 3, 7, 3), FontSize = 11 };
            b.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = ex.Message; } };
            parent.Children.Add(b);
            return b;
        }
        var intervalPicker = new ComboBox { ItemsSource = new[] { 1, 2, 5, 10 }, SelectedIndex = 1, Width = 46, Margin = new Thickness(0, 0, 4,
            3), ToolTip = "Intervalo entre muestras en segundos" };
        monitorBar.Children.Add(intervalPicker);
        monitorBar.Children.Add(new TextBlock { Text = "s", Foreground = muted, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0) });
        var durationPicker = new ComboBox { ItemsSource = new MonitorDuration[] { new("Continuo", null), new("30 s", 30), new("5 min", 300),
new("15 min", 900), new("30 min", 1800), new("1 h", 3600) }, DisplayMemberPath = "Label", SelectedIndex = 0, Width = 85,
            Margin = new Thickness(0, 0, 4, 3) };
        monitorBar.Children.Add(durationPicker);
        var toggle = ActionButton(monitorBar, "Activar en vivo", () => { });
        var pause = ActionButton(monitorBar, "Pausar", () => { });
        var monitorLabel = new TextBlock { Foreground = muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
        monitorBar.Children.Add(monitorLabel);
        var chart = new Canvas { Width = 480, Height = 45, Background = surface, ClipToBounds = true };
        var view = new Viewbox { Height = 48, Stretch = Stretch.Fill, Child = chart };
        shell.Children.Add(view);
        for (int i = 0; i <= 3; i++)
            chart.Children.Add(new System.Windows.Shapes.Line { X1 = 0, X2 = 480, Y1 = i * 15, Y2 = i * 15, Stroke = border, StrokeThickness = 0.6 });
        var line = new System.Windows.Shapes.Path { Stroke = fg, StrokeThickness = 1.5 };
        chart.Children.Add(line);
        var graphSelect = new ComboBox { ItemsSource = new[] { "CPU", "RAM", "C:", "D:", "GPU Intel", "GPU NVIDIA motor" }, SelectedIndex = 2,
            Width = 92, FontSize = 11, Margin = new Thickness(4, 0, 4, 0) };
        monitorBar.Children.Add(graphSelect);
        var chartLabel = new TextBlock { FontSize = 10, Foreground = muted, TextTrimming = TextTrimming.CharacterEllipsis };
        shell.Children.Add(chartLabel);
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        shell.Children.Add(actions);
        ActionButton(actions, "Diagnóstico", () => NavigateRoute(new("Diagnóstico", 15)));
        ActionButton(actions, "Estadísticas", () => ShowMonitorStatistics());
        ActionButton(actions, "Comparaciones", () => NavigateRoute(new("Mediciones comparables", 5, "performance")));
        ActionButton(actions, "Detalles", () => NavigateRoute(new("Detalles y configuración inicial", 1, "details")));
        ActionButton(actions, "Monitor de recursos", () => WindowsQuery.Open("resmon.exe"));
        var summary = new TextBlock { FontSize = 11, Foreground = muted, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
        shell.Children.Add(summary);
        HealthSnapshot? health = null;
        try
        {
            health = ComputerHealth.Last();
        }
        catch { }
        void Set(string name, string value, string state, int verdict)
        {
            var f = fields[name];
            f.Value.Text = value;
            f.State.Text = state;
            f.State.ToolTip = state;
            var ink = verdict == 1 ? Dash("#15803D", "#4ADE80") : verdict == -1 ? Dash("#B91C1C", "#F87171") : muted;
            f.Value.Foreground = verdict == 0 ? fg : ink;
            f.State.Foreground = ink;
        }
        void StaticTile(string name, HealthTile? t)
        {
            if (t is null)
            {
                Set(name, "—", "Sin verificar", 0);
                return;
            }
            int verdict = t.State == ComputerHealth.Normal ? 1 : t.State == ComputerHealth.Critical || t.State == ComputerHealth.Review &&
                name is not ("CPU" or "RAM" or "Disco C" or "Disco D" or "GPU NVIDIA" or "GPU Intel") ? -1 : 0;
            Set(name, t.Value, t.State == ComputerHealth.Unknown ? "Sin verificar" : t.State, verdict);
        }
        void Refresh()
        {
            var session = continuous.Current();
            var running = continuous.IsRunning;
            toggle.Content = running ? "Desactivar en vivo" : "Activar en vivo";
            pause.Content = continuous.IsPaused ? "Reanudar" : "Pausar";
            pause.IsEnabled = running;
            intervalPicker.IsEnabled = durationPicker.IsEnabled = !running;
            stamp.Text = health is null ? "Diagnóstico general: pendiente" : $"Diagnóstico general: {health.Date.LocalDateTime:g}";
            foreach (var (name, key, oldName) in new[] { ("CPU", "CPU", "Procesador"), ("RAM", "RAM", "Memoria RAM"), ("Disco C", "C:",
                "Actividad C:"), ("Disco D", "D:", "Actividad D:") })
            {
                var metric = session?.Metrics.FirstOrDefault(x => x.Name == key);
                if (metric is not { Valid: > 0 })
                {
                    if (running)
                        Set(name, "—", "Esperando medición", 0);
                    else
                        StaticTile(name, health?.Tiles.FirstOrDefault(x => x.Name == oldName));
                    continue;
                }
                var latency = session?.Metrics.FirstOrDefault(x => x.Name == key + " latency");
                string assessment = ContinuousMonitor.Assessment(metric, latency);
                int verdict = assessment.Contains("/ revisar") ? -1 : metric.Valid >= 3 && metric.HighSamples == 0 ? 1 : 0;
                Set(name, metric.Last is double v ? $"{v:N0}%" : "—", assessment, verdict);
            }
            var gpu = health?.Tiles.FirstOrDefault(x => x.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) && !x.Name.StartsWith("Temperatura"));
            var gpuMetric = session?.Metrics.FirstOrDefault(x => x.Name == "GPU NVIDIA motor");
            if (gpuMetric is { Last: double nv })
                Set("GPU NVIDIA", $"{nv:N0}%", "Motor más activo", gpuMetric.Valid >= 3 && gpuMetric.HighSamples == 0 ? 1 : 0);
            else if (session?.Metrics.FirstOrDefault(x => x.Name == "GPU NVIDIA") is { Last: double driver })
                Set("GPU NVIDIA", $"{driver:N0}%", "Sensor del controlador · 15 s", 0);
            else if (running)
                Set("GPU NVIDIA", "—", "Sin lectura en vivo", 0);
            else
                StaticTile("GPU NVIDIA", gpu);
            var intel = session?.Metrics.FirstOrDefault(x => x.Name == "GPU Intel");
            if (intel is { Last: double iv })
                Set("GPU Intel", $"{iv:N0}%", "Motor más activo", intel.Valid >= 3 && intel.HighSamples == 0 ? 1 : 0);
            else
                Set("GPU Intel", "—", "Sin verificar", 0);
            var freq = session?.Metrics.FirstOrDefault(x => x.Name == "CPU MHz");
            if (freq is { Last: double mhz })
                Set("CPU GHz", $"{mhz / 1000:N2}", "Frecuencia reportada", 0);
            else
                StaticTile("CPU GHz", health?.Tiles.FirstOrDefault(x => x.Name == "Frecuencia CPU"));
            if (health?.Limits is { } limits)
            {
                int found = limits.Findings.Count(x => x.State == HardwareLimits.Configured);
                int pending = limits.Findings.Count(x => x.State is HardwareLimits.Possible or HardwareLimits.Unknown);
                Set("Restricciones", found > 0 ? $"{found} detectadas" : pending > 0 ? "Por verificar" : "Sin hallazgos",
                    pending > 0 ? $"{pending} por revisar" : "Según diagnóstico", found > 0 ? -1 : pending > 0 ? 0 : 1);
            }
            else
                Set("Restricciones", "—", "Sin verificar", 0);
            monitorLabel.Text = session is null ? "Sin sesión" : $"{session.State} · {session.Samples:N0} muestras · {TimeSpan.FromSeconds(session.ActiveSeconds):hh\\:mm\\:ss}";
            var recent = session?.Recent.TakeLast(60).ToArray() ?? [];
            string metricKey = graphSelect.SelectedItem as string ?? "C:";
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                bool drawing = false;
                for (int i = 0; i < recent.Length; i++)
                {
                    if (!recent[i].Values.TryGetValue(metricKey, out var raw) || raw is not double v)
                    {
                        drawing = false;
                        continue;
                    }
                    var p = new Point(i * 480d / Math.Max(1, recent.Length - 1), 45 - 45 * Math.Clamp(v, 0, 100) / 100);
                    if (drawing)
                        ctx.LineTo(p, true, false);
                    else
                    {
                        ctx.BeginFigure(p, false, false);
                        drawing = true;
                    }
                }
            }
            geometry.Freeze();
            line.Data = geometry;
            var disk = session?.Metrics.FirstOrDefault(x => x.Name == metricKey);
            chartLabel.Text = disk is null ? $"{metricKey} · últimas 60 muestras (activa el monitor)" : $"{metricKey} · prom. {disk.Mean:N1}% · máx. {disk.Max:N0}% · P95 {disk.P95:N0}% · últimas 60 muestras";
            summary.Text = session?.Error ?? "";
            summary.Visibility = string.IsNullOrEmpty(summary.Text) ? Visibility.Collapsed : Visibility.Visible;
            if (++optimizationAge >= 30)
                RefreshOptimization();
        }
        toggle.Click += async (_, _) =>
        {
            try
            {
                if (continuous.IsRunning)
                {
                    toggle.IsEnabled = false;
                    await continuous.StopAsync();
                    toggle.IsEnabled = true;
                }
                else
                {
                    continuous.Start((int)(intervalPicker.SelectedItem ?? 2), ((MonitorDuration)durationPicker.SelectedItem).Seconds);
                }
                Refresh();
            }
            catch (Exception ex) { status.Text = ex.Message; toggle.IsEnabled = true; }
        };
        pause.Click += (_, _) => { continuous.TogglePause(); Refresh(); };
        Refresh();
        dashboardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        dashboardTimer.Tick += (_, _) => Refresh();
        dashboardTimer.Start();
    }
    private void ShowMonitorStatistics()
    {
        var snapshot = continuous.Current();
        var dialog = new Window { Owner = this, Title = "Estadísticas de monitorización", Width = 760, Height = 440, MinWidth = 560,
            MinHeight = 300, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#F3F6FA") };
        var panel = new DockPanel { Margin = new Thickness(10) };
        var note = new TextBlock { Text = "Estadísticas acumuladas. P95/mediana aproximados en porcentajes. E/S total no identifica unidad; GPU por motor más activo; NVIDIA también usa sensor del controlador.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(note, Dock.Top);
        panel.Children.Add(note);
        var tabs = new TabControl();
        panel.Children.Add(tabs);
        var table = MakeGrid(snapshot?.Metrics ?? [], [("Indicador", "Name"), ("Válidas", "Valid"), ("Faltantes", "Missing"), ("Mínimo", "Min"),
("Media", "Mean"), ("Máximo", "Max"), ("Mediana", "Median"), ("P95", "P95"), ("Picos", "HighSamples"), ("Tramo alto (s)", "LongestHighSeconds"),
            ("Saturación + latencia (s)", "LongestCorrelatedSeconds")]);
        table.MaxHeight = double.PositiveInfinity;
        tabs.Items.Add(new TabItem { Header = "Estadísticas", Content = table });
        var processText = new TextBox { IsReadOnly = true, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
TextWrapping = TextWrapping.Wrap, Text = snapshot is null ? "Sin datos" : string.Join(Environment.NewLine, snapshot.Recent.Where(x =>
x.Processes is { Length: > 0 }).Reverse().Select(x => x.Date.ToString("g") + Environment.NewLine + string.Join(Environment.NewLine,
            x.Processes!) + Environment.NewLine)) };
        tabs.Items.Add(new TabItem { Header = "Procesos por intervalo", Content = processText });
        dialog.Content = panel;
        dialog.ShowDialog();
    }
    private sealed record MonitorDuration(string Label, int? Seconds);
}
