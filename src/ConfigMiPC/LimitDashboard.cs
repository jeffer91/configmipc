using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void LimitDashboard(Panel parent, LimitSnapshot? result, Action<HealthSnapshot> refresh)
    {
        var wrap = OverviewCard(parent, "Aprovechamiento del hardware");
        OverviewText(wrap, "Restricciones configuradas, capacidad reconocida y posibles mejoras. No se eliminan protecciones del fabricante.", 13);
        if (result is null)
        {
            OverviewText(wrap, "Ejecuta el diagnóstico general para identificar restricciones. No se aplican cambios sin autorización.");
            return;
        }
        var count = result.Findings.Count(x => x.State == HardwareLimits.Configured);
        var possible = result.Findings.Count(x => x.State == HardwareLimits.Possible);
        var unknown = result.Findings.Count(x => x.State == HardwareLimits.Unknown);
        OverviewText(wrap, "Resultado de la última captura · la ausencia de una restricción conocida no garantiza capacidad máxima.", 12);
        var overview = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        wrap.Children.Add(overview);
        foreach (var entry in new[] { ("Configuradas", count, "#B91C1C"), ("Por revisar", possible, "#B91C1C"), ("No comprobadas", unknown, "#64748B") })
        {
            var cell = new StackPanel();
            overview.Children.Add(new Border { Background = Brush("#F1F5F9"), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 4, 6, 6), Padding = new Thickness(5), Child = cell });
            OverviewText(cell, entry.Item1, 12);
            cell.Children.Add(new TextBox { Text = entry.Item2.ToString(), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brush(entry.Item3), IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0) });
        }
        var details = new Expander { Header = "Ver comprobaciones por componente", IsExpanded = false, Margin = new Thickness(0, 2, 0, 3) };
        wrap.Children.Add(details);
        var list = new StackPanel();
        details.Content = list;
        var table = new DataGrid { ItemsSource = result.Findings, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 27, MaxHeight = 220, Margin = new Thickness(0, 2, 0, 2) };
        table.Columns.Add(new DataGridTextColumn { Header = "Componente", Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1.1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Medición", Binding = new System.Windows.Data.Binding("Value"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Estado", Binding = new System.Windows.Data.Binding("State"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        list.Children.Add(table);
        var detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinHeight = 45, MaxHeight = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        list.Children.Add(detail);
        table.SelectionChanged += (_, _) =>
        {
            if (table.SelectedItem is LimitFinding item)
            {
                detail.Text = item.Detail;
                detail.Foreground = Brush(item.State switch
                {
                    HardwareLimits.Configured or HardwareLimits.Possible => "#B91C1C",
                    HardwareLimits.Clear => "#15803D",
                    _ => "#64748B"
                });
            }
        };
        if (result.Findings.Length > 0)
            table.SelectedIndex = 0;
        var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 5) };
        wrap.Children.Add(actions);
        void Link(string label, Action action)
        {
            var b = new Button { Content = label, Margin = new Thickness(0, 0, 5, 5) };
            b.Click += (_, _) => { try { action(); } catch (Exception ex) { status.Text = ex.Message; } };
            actions.Children.Add(b);
        }
        if (PowerLimitReview.CanApply(result.Power) || PowerLimitReview.CanApplyBoost(result.Power))
            OverviewText(wrap, "Hay topes de CPU corregibles. Se corrigen con «Optimizar todo» (categoría «Quitar topes de CPU»), con respaldo y restauración.", 12);
        Link("Energía de Windows", () => WindowsQuery.Open("ms-settings:powersleep"));
        Link("Gráficos por aplicación", () => WindowsQuery.Open("ms-settings:display-advancedgraphics"));
        Link("Pantalla avanzada", () => WindowsQuery.Open("ms-settings:display-advanced"));
        Link("Memoria virtual / sistema", () => WindowsQuery.Open("SystemPropertiesAdvanced.exe"));
        Link("Revisar arranque (MSConfig)", () => WindowsQuery.Open("msconfig.exe"));
        OverviewText(wrap, "Los accesos oficiales son de revisión manual. No se cambian BCD, BIOS, memoria virtual, frecuencias ni voltajes. La verificación de un ajuste no demuestra más FPS.", 12);
    }
}
