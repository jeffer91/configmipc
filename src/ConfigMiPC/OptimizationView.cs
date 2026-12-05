using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Modules;
namespace ConfigMiPC;

// RC14 · Optimización inteligente: estado, Optimizar todo, permisos, automática y restauración.
public sealed partial class MainWindow
{
    private static OptimizationEngine Optimizer => OptimizationRuntime.Default;

    private static string StateColor(string state) => state switch
    {
        CheckState.Correct => "#15803D",
        CheckState.Fix or CheckState.NeedsPermission or CheckState.Conflict => "#B91C1C",
        _ => "#64748B"
    };
    private static string ChangeColor(string status) => status switch
    {
        ChangeStatus.Verified or ChangeStatus.Restored => "#15803D",
        ChangeStatus.NotVerified or ChangeStatus.Backed => "#B91C1C",
        _ => "#64748B"
    };

    private void MigrateOptimizationRecords()
    {
        try
        {
            Optimizer.MigrateLegacy();
        }
        catch (Exception ex) { status.Text = "No se pudo importar el registro de CPU de RC13: " + ex.Message; }
    }

    /// <summary>Permisos por categoría. Devuelve true si el usuario guardó al menos una categoría.</summary>
    private bool ShowOptimizationPermissions()
    {
        var policy = Optimizer.Policy();
        var dialog = new Window { Owner = this, Title = "Permisos de optimización", Width = 560, SizeToContent = SizeToContent.Height,
ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brush("#F3F6FA"),
            FontFamily = FontFamily, FontSize = 13 };
        var root = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        root.Children.Add(new TextBlock { Text = "¿Qué puede corregir ConfigMiPC?", FontSize = 17, FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#172033") });
        root.Children.Add(new TextBlock { Text = "Marca solo lo que quieras. Antes de cada cambio se guarda el valor anterior, después se comprueba y siempre puedes restaurarlo.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("#475569"), Margin = new Thickness(0, 4, 0, 10) });
        var boxes = new List<(CheckBox Box, string Id)>();
        foreach (var category in OptimizationCategories.All)
        {
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = category.Title, FontWeight = FontWeights.SemiBold, Foreground = Brush("#172033") });
            body.Children.Add(new TextBlock { Text = category.Does, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#334155"),
                Margin = new Thickness(0, 2, 0, 0) });
            body.Children.Add(new TextBlock { Text = category.Effect, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#64748B"),
                FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            var box = new CheckBox { Content = body, IsChecked = policy.Allows(category.Id), VerticalContentAlignment = VerticalAlignment.Top };
            System.Windows.Automation.AutomationProperties.SetName(box, category.Title);
            root.Children.Add(new Border { Background = Brushes.White, BorderBrush = Brush("#DCE3EC"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8), Child = box });
            boxes.Add((box, category.Id));
        }
        var auto = new CheckBox { Content = "Mantenerlo automáticamente (Guardian revisa cada 10 minutos y al conectar el cargador)",
            IsChecked = policy.Automatic, Margin = new Thickness(2, 4, 0, 6) };
        root.Children.Add(auto);
        root.Children.Add(new TextBlock { Text = "Nunca se cambia: configuración con batería, BIOS, voltajes, ventiladores, límites eléctricos ni el estado mínimo de la CPU. Con un juego u OBS abierto los cambios esperan.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Brush("#64748B"), Margin = new Thickness(0, 0, 0, 12) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Guardar permisos", IsDefault = true, Background = Brush("#1D4ED8"), Foreground = Brushes.White,
            Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 6, 0) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Padding = new Thickness(14, 5, 14, 5) };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        bool saved = false;
        save.Click += (_, _) =>
        {
            try
            {
                var selected = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Id).ToArray();
                Optimizer.SavePolicy(selected, auto.IsChecked == true);
                saved = selected.Length > 0;
                dialog.DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(dialog, "No se guardaron los permisos: " + ex.Message, "Permisos", MessageBoxButton.OK,
                MessageBoxImage.Warning); }
        };
        dialog.Content = root;
        dialog.ShowDialog();
        if (saved && Optimizer.Policy().Automatic)
            WarnGuardianForAutomatic();
        return saved;
    }

    private void WarnGuardianForAutomatic()
    {
        bool enabled = false;
        try
        {
            enabled = GuardianStore.Settings().Enabled;
        }
        catch { }
        if (!enabled)
            status.Text = "Optimización automática guardada. Activa Guardian (Ajustes → Guardian) para que se mantenga con la ventana cerrada.";
    }

    /// <summary>Flujo completo de Optimizar todo: permisos si faltan, vista previa, aplicación verificada.</summary>
    private async Task OptimizeAll(Action? after = null)
    {
        if (OperationActive)
        {
            status.Text = "Hay una operación activa; espera a que termine.";
            return;
        }
        MigrateOptimizationRecords();
        if (!Optimizer.Policy().HasConsent && !ShowOptimizationPermissions())
        {
            status.Text = "Sin permisos guardados no se cambia nada.";
            after?.Invoke();
            return;
        }
        OptimizationCheck[] checks;
        try
        {
            checks = Optimizer.Plan();
        }
        catch (Exception ex) { status.Text = "No se pudo leer la configuración de energía: " + ex.Message; return; }
        var fix = checks.Where(c => c.State == CheckState.Fix).ToArray();
        if (fix.Length == 0)
        {
            var waiting = checks.FirstOrDefault(c => c.State is CheckState.Deferred or CheckState.Conflict);
            var permission = checks.FirstOrDefault(c => c.State == CheckState.NeedsPermission);
            status.Text = permission is not null ? $"{permission.Title}: necesita permiso. Pulsa «Permisos» para autorizarlo."
                : waiting is not null ? $"{waiting.Title}: {waiting.Reason}"
                : "Todo correcto: no hace falta cambiar nada.";
            after?.Invoke();
            return;
        }
        var lines = string.Join(Environment.NewLine, fix.Select(c => $"•  {c.Title}:  {c.Current}  →  {c.Target}"));
        if (MessageBox.Show(this, "ConfigMiPC va a cambiar:" + Environment.NewLine + Environment.NewLine + lines + Environment.NewLine +
Environment.NewLine + "Se guarda el valor anterior de cada ajuste y después se comprueba. Puedes restaurarlo cuando quieras.", "Optimizar todo",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.OK) != MessageBoxResult.OK)
        {
            status.Text = "Optimización cancelada; no se cambió nada.";
            return;
        }
        await RunDiagnostic("Optimizando y verificando ajustes...", async token =>
        {
            var run = await Task.Run(() => Optimizer.Apply("Manual", token), token);
            status.Text = run.Message + (run.Changes.Any(c =>
                c.Status == ChangeStatus.Verified) ? " Para saber si va más rápido, compara en Mediciones comparables." : "");
        }, deferDuringGaming: true);
        after?.Invoke();
    }

    private async Task RestoreAllOptimizations(Action? after = null)
    {
        if (OperationActive)
        {
            status.Text = "Hay una operación activa; espera a que termine.";
            return;
        }
        MigrateOptimizationRecords();
        var active = Optimizer.ActiveChanges();
        if (active.Length == 0)
        {
            status.Text = "No hay ajustes de ConfigMiPC pendientes de restaurar.";
            after?.Invoke();
            return;
        }
        var lines = string.Join(Environment.NewLine, active.Select(c => $"•  {c.Title}:  {c.AfterLabel}  →  {c.BeforeLabel}"));
        if (MessageBox.Show(this, "Se devolverán los valores anteriores:" + Environment.NewLine + Environment.NewLine + lines +
            Environment.NewLine + Environment.NewLine + "Si cambiaste alguno después, se respeta tu cambio. La optimización automática se desactiva para no volver a aplicarlos.", "Restaurar todo", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        await RunDiagnostic("Restaurando ajustes...", async token =>
        {
            var result = await Task.Run(() => Optimizer.RestoreAll(), token);
            int ok = result.Count(x => x.Status == ChangeStatus.Restored), kept = result.Count(x => x.Status == ChangeStatus.KeptExternal);
            status.Text = $"{ok} de {result.Length} ajustes restaurados y comprobados" +
                (kept > 0 ? $" · {kept} conservados porque los cambiaste después" : "") + ".";
        });
        after?.Invoke();
    }

    private async Task RestoreOneOptimization(OptimizationChange change, Action? after)
    {
        if (OperationActive)
        {
            status.Text = "Hay una operación activa; espera a que termine.";
            return;
        }
        if (MessageBox.Show(this, $"¿Restaurar «{change.Title}» a {change.BeforeLabel}?", "Restaurar ajuste", MessageBoxButton.OKCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        await RunDiagnostic("Restaurando " + change.Title + "...", async token =>
        {
            var r = await Task.Run(() => Optimizer.Restore(change.Id), token);
            status.Text = $"{change.Title}: {r.Status}. {r.Detail}";
        });
        after?.Invoke();
    }

    // Pantalla Rendimiento → Optimización inteligente.
    private void OptimizationWorkspace()
    {
        MigrateOptimizationRecords();
        var host = new StackPanel();
        content.Children.Add(host);
        void Redraw()
        {
            host.Children.Clear();
            BuildOptimizationPanel(host, Redraw);
        }
        Redraw();
        var limits = new Expander { Header = "Restricciones del último diagnóstico (solo lectura)", IsExpanded = false, Margin = new Thickness(0, 6, 0, 0) };
        var limitPanel = new StackPanel();
        limits.Content = limitPanel;
        content.Children.Add(limits);
        void ShowLimits(HealthSnapshot? result)
        {
            limitPanel.Children.Clear();
            LimitDashboard(limitPanel, result?.Limits, ShowLimits);
        }
        ShowLimits(ComputerHealth.Last());
    }

    private void BuildOptimizationPanel(Panel host, Action redraw)
    {
        OptimizationCheck[] checks;
        OptimizationSummary summary;
        OptimizationChange[] journal;
        try
        {
            checks = Optimizer.Plan();
            summary = Optimizer.Summary(checks);
            journal = Optimizer.Journal();
        }
        catch (Exception ex) { host.Children.Add(new TextBlock { Text = "No se pudo leer el estado: " + ex.Message,
            TextWrapping = TextWrapping.Wrap }); return; }

        // Resumen
        var card = OverviewCard(host, "Estado de la optimización");
        var headline = summary.Fix > 0 ? $"{summary.Fix} ajuste(s) por corregir" : summary.Correct > 0 ? "Todo lo comprobable está correcto" : "Sin datos suficientes";
        card.Children.Add(new TextBlock { Text = headline, FontSize = 18, FontWeight = FontWeights.SemiBold,
            Foreground = Brush(summary.Fix > 0 ? "#B91C1C" : summary.Correct > 0 ? "#15803D" : "#64748B") });
        var detail = summary.Text + " · Automática: " + (summary.Automatic ? "activa" +
            (summary.NextReview is { } next ? $" · próxima revisión {next.LocalDateTime:t}" : "") : "desactivada");
        if (summary.LastRun is { } last)
            detail += $" · Última: {last.LocalDateTime:g} — {summary.LastResult}";
        card.Children.Add(new TextBlock { Text = detail, FontSize = 12, Foreground = Brush("#475569"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 6) });

        var bar = new WrapPanel();
        card.Children.Add(bar);
        Button AddAction(string label, Func<Task> work, bool primary = false)
        {
            var b = new Button { Content = label, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(12, 4, 12, 4) };
            if (primary)
            {
                b.Background = Brush("#1D4ED8");
                b.Foreground = Brushes.White;
                b.FontWeight = FontWeights.SemiBold;
            }
            b.Click += async (_, _) => { try { await work(); } catch (Exception ex) { status.Text = ex.Message; } };
            bar.Children.Add(b);
            return b;
        }
        AddAction("Optimizar todo", () => OptimizeAll(redraw), true);
        var restore = AddAction("Restaurar todo", () => RestoreAllOptimizations(redraw));
        restore.IsEnabled = summary.ActiveChanges > 0;
        AddAction("Permisos…", () => { ShowOptimizationPermissions(); redraw(); return Task.CompletedTask; });
        var automatic = new CheckBox { Content = "Mantener automáticamente", IsChecked = summary.Automatic,
VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 4),
            ToolTip = "Guardian revisa cada 10 minutos y al conectar el cargador. Solo aplica lo que autorizaste." };
        automatic.Click += (_, _) =>
        {
            try
            {
                if (automatic.IsChecked == true && !Optimizer.Policy().HasConsent && !ShowOptimizationPermissions())
                {
                    redraw();
                    return;
                }
                if (Optimizer.Policy().HasConsent)
                    Optimizer.SetAutomatic(automatic.IsChecked == true);
                if (automatic.IsChecked == true)
                    WarnGuardianForAutomatic();
                else
                    status.Text = "Optimización automática desactivada. Los ajustes aplicados se conservan; usa «Restaurar todo» si quieres deshacerlos.";
            }
            catch (Exception ex) { status.Text = ex.Message; }
            redraw();
        };
        bar.Children.Add(automatic);

        // Ajustes comprobados
        var table = OverviewCard(host, "Ajustes comprobados");
        var grid = new Grid();
        table.Children.Add(grid);
        foreach (var w in new[] { 1.3, 1.1, 1.1, 1.0, 2.6 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        int row = 0;
        void Cell(string text, int col, string? color = null, bool bold = false, string? tip = null)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 8, 3), FontSize = 12,
                Foreground = Brush(color ?? "#172033"), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, ToolTip = tip };
            Grid.SetRow(t, row);
            Grid.SetColumn(t, col);
            grid.Children.Add(t);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (h, i) in new[] { "Ajuste", "Ahora", "Recomendado", "Estado", "Motivo" }.Select((h, i) => (h, i)))
            Cell(h, i, "#64748B", true);
        foreach (var c in checks)
        {
            row++;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Cell(c.Title, 0, bold: true);
            Cell(c.Current, 1);
            Cell(c.Target, 2);
            var mark = c.State == CheckState.Correct ? "✓ " : c.State is CheckState.Fix or CheckState.NeedsPermission or CheckState.Conflict ? "✕ " : "• ";
            Cell(mark + c.State, 3, StateColor(c.State), true);
            Cell(c.Reason, 4, "#475569");
        }

        // Cambios recientes
        var history = OverviewCard(host, "Cambios hechos por ConfigMiPC");
        var recent = journal.Take(8).ToArray();
        if (recent.Length == 0)
            history.Children.Add(new TextBlock { Text = "Todavía no hay cambios. Pulsa «Optimizar todo» para empezar.",
                Foreground = Brush("#64748B"), FontSize = 12 });
        foreach (var change in recent)
        {
            var line = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            if (ChangeStatus.IsActive(change.Status))
            {
                var undo = new Button { Content = "Restaurar", Padding = new Thickness(8, 1, 8, 1), MinHeight = 22, FontSize = 11,
                    Margin = new Thickness(6, 0, 0, 0) };
                undo.Click += async (_, _) => { try { await RestoreOneOptimization(change, redraw); } catch (Exception ex) { status.Text = ex.Message; } };
                DockPanel.SetDock(undo, Dock.Right);
                line.Children.Add(undo);
            }
            var state = new TextBlock { Text = change.Status, FontSize = 12, FontWeight = FontWeights.SemiBold,
Foreground = Brush(ChangeColor(change.Status)), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = change.Detail };
            DockPanel.SetDock(state, Dock.Right);
            line.Children.Add(state);
            line.Children.Add(new TextBlock { Text = $"{change.Date.LocalDateTime:g} · {change.Title}: {change.BeforeLabel} → {change.AfterLabel} · {change.Origin}", FontSize = 12, Foreground = Brush("#172033"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = change.Detail });
            history.Children.Add(line);
        }
        var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        history.Children.Add(foot);
        foot.Children.Add(new TextBlock { Text = "Comprobar un ajuste no demuestra que el equipo vaya más rápido. ", FontSize = 12,
            Foreground = Brush("#64748B"), VerticalAlignment = VerticalAlignment.Center });
        var compare = new Button { Content = "Medir antes/después", Padding = new Thickness(8, 1, 8, 1), MinHeight = 22, FontSize = 11 };
        compare.Click += (_, _) => NavigateRoute(new("Mediciones comparables", 5, "performance"));
        foot.Children.Add(compare);
    }
}
