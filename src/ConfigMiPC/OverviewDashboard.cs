using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private StackPanel OverviewCard(Panel parent, string heading)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = heading, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush("#172033"), Margin = new Thickness(0, 0, 0, 4) });
        parent.Children.Add(new Border { Background = Brushes.White, BorderBrush = Brush("#DCE3EC"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 0, 6, 6), Child = panel });
        return panel;
    }
    private void OverviewText(Panel parent, string value, int size = 14)
    {
        parent.Children.Add(new TextBox { Text = value, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Brush("#172033"), FontSize = size, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 2) });
    }
    private void DetailedOverviewDashboard()
    {
        var volumes = VolumeService.Read();
        var settings = GuardianStore.Settings();
        var state = GuardianStore.State();
        var games = GamingSession.Detect();
        var authorization = GamingSession.Current();
        var system = volumes.FirstOrDefault(v => v.IsSystem);
        var free = system is null || system.TotalBytes <= 0 ? (double?)null : 100d * system.FreeBytes / system.TotalBytes;
        var space = system is null ? "Sin medición" : SystemStorageReview.Level(system.FreeBytes, system.TotalBytes);
        var extra = new Expander { Header = "Estado actual, almacenamiento y actividad de ConfigMiPC", IsExpanded = false, Margin = new Thickness(0, 4, 0, 6) };
        var supplementary = new StackPanel();
        extra.Content = supplementary;
        content.Children.Add(extra);
        var top = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        top.SizeChanged += (_, _) => { int columns = top.ActualWidth >= 1100 ? 3 : 2; if (top.Columns != columns) top.Columns = columns; };
        supplementary.Children.Add(top);
        var disk = OverviewCard(top, "Almacenamiento del sistema");
        OverviewText(disk, space, 19);
        OverviewText(disk, system is null ? "Unidad no disponible" : $"{system.Root} · {system.FreeGB:N1} GB libres · {free:N1}% · meta 40 % libre");
        var guardian = OverviewCard(top, "Guardian");
        OverviewText(guardian, !settings.Enabled ? "Desactivado" : !state.IsRecent ? "Sin actividad reciente" : settings.Paused ? "Pausado" : "Activo", 19);
        OverviewText(guardian, settings.Enabled && state.IsRecent ? $"CPU: {state.GuardianCpuPercent?.ToString("N2") ?? "Sin muestra"} % · RAM: {state.GuardianWorkingSetBytes / 1048576d:N1} MB" : "Sin telemetría reciente");
        var gaming = OverviewCard(top, "Gaming");
        OverviewText(gaming, games.Length == 0 ? "Sin juego detectado" : string.Join(", ", games.Select(g => g.Name).Distinct()), 19);
        OverviewText(gaming, authorization is not null && games.Contains(authorization.Game) ? "Sesión autorizada" : "Sin sesión autorizada");
        if (GamingTuning.Pending() is not null)
            OverviewText(gaming, "Ajustes pendientes de restauración");
        var pendingClosures = GamingClosureJournal.History().Count(GamingClosureJournal.NeedsReview);
        if (pendingClosures > 0)
            OverviewText(gaming, $"{pendingClosures} solicitudes de cierre por revisar en Gaming.");
        var storage = OverviewCard(supplementary, "Unidades locales · estado actual");
        var growth = state.Alerts.FirstOrDefault(a => a.Kind == "Crecimiento de C");
        if (growth is not null)
            OverviewText(storage, "Último aviso de crecimiento: " + growth.Message, 12);
        var preferred = PreferenceStore.Load();
        var units = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        storage.Children.Add(units);
        foreach (var v in volumes)
        {
            var unit = new StackPanel { Margin = new Thickness(0, 0, 12, 2) };
            units.Children.Add(unit);
            OverviewText(unit, $"{v.Root} {v.Label} · {v.FreeGB:N1} GB libres de {v.TotalGB:N1} GB" + (v.IsSystem ? " · Windows y dependencias necesarias" : preferred is not null && VolumeService.Matches(v, preferred) ? " · Programas, juegos y archivos compatibles" : ""));
            unit.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = v.UsedPercent, Height = 6, Margin = new Thickness(0, 1, 0, 2), Foreground = Brush(HealthColor(ComputerHealth.SpaceState(v.FreeBytes, v.TotalBytes))) });
            OverviewText(unit, $"{v.UsedPercent:N1}% ocupado", 12);
        }
        var bottom = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        supplementary.Children.Add(bottom);
        var operations = OverviewCard(bottom, "Últimas operaciones");
        var recent = OperationJournal.Read().Take(3).ToArray();
        OverviewText(operations, recent.Length == 0 ? "Sin solicitudes registradas." : string.Join(Environment.NewLine, recent.Select(x => $"{x.Label} · {x.State} · {x.Updated.LocalDateTime:g}")));
        if (recent.Any(x => x.State is "En espera" or "En ejecución" or "Revisión necesaria"))
            OverviewText(operations, "Revisa operaciones pendientes o interrumpidas en Historial; no se ejecutan nuevamente sin autorización.");
        var alerts = OverviewCard(bottom, "Recomendaciones y avisos");
        var rules = RuleStore.Load();
        var ratings = OptimizationFeedback.Read();
        var visibleAlerts = state.Alerts.Where(a => RecommendationPolicy.Visible(a, rules, ratings)).ToArray();
        OverviewText(alerts, $"{visibleAlerts.Length} avisos vigentes según reglas · {state.AvailableUpdates.Length} actualizaciones en última consulta");
        if (state.LastUpdateAttempt is not null)
            OverviewText(alerts, "Actualizaciones: " + state.UpdateReviewStatus + " · " + state.LastUpdateAttempt.Value.LocalDateTime.ToString("g"));
        if (visibleAlerts.Length == 0)
            OverviewText(alerts, "No hay avisos registrados; esto no certifica la salud del equipo.");
        foreach (var a in visibleAlerts.OrderByDescending(a => a.Kind == "Almacenamiento" || a.Kind == "Gaming" && a.Message.Contains("pendiente", StringComparison.OrdinalIgnoreCase)).ThenByDescending(a => a.Date).Take(3))
            OverviewText(alerts, $"{a.Date.LocalDateTime:g} · {a.Kind}: {a.Message}");
        var actions = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
        supplementary.Children.Add(actions);
        void Quick(string text, Action action)
        {
            var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 2), Padding = new Thickness(10, 4, 10, 4) };
            button.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = ex.Message; } };
            actions.Children.Add(button);
        }
        Quick("Revisar recomendaciones", () => NavigateRoute(new("Recomendaciones", 5, "alerts")));
        Quick("Organizar almacenamiento", () => NavigateRoute(new("Almacenamiento", 4)));
        Quick("Ubicación de programas", () => NavigateRoute(new("Ubicación de programas", 10)));
        Quick("Actualizar resumen", Render);
        var setup = new Expander { Header = "Configuración inicial y comprobaciones", IsExpanded = false, Margin = new Thickness(0, 8, 0, 0) };
        var guided = new StackPanel();
        bool built = false;
        setup.Content = guided;
        content.Children.Add(setup);
        setup.Expanded += (_, _) =>
        {
            if (built)
                return;
            int start = content.Children.Count;
            try
            {
                GuidedSteps(volumes);
                built = true;
            }
            catch (Exception ex) { renderError = ex.Message; OverviewText(guided, "No se pudo cargar el asistente: " + ex.Message); }
            finally { while (content.Children.Count > start) { var child = content.Children[start]; content.Children.RemoveAt(start); guided.Children.Add(child); } }
        };
    }
}
