using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private static string HealthColor(string state) => state switch
    {
        ComputerHealth.Normal => "#15803D",
        ComputerHealth.Review or ComputerHealth.Critical => "#B91C1C",
        _ => "#64748B"
    };
    private void HealthDashboard()
    {
        var toolbar = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        content.Children.Add(toolbar);
        var run = new Button { Content = "Ejecutar diagnóstico", Background = Brush("#172033"), Foreground = Brushes.White,
            Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 3) };
        toolbar.Children.Add(run);
        var duration = new ComboBox { ItemsSource = new[] { 3, 30, 60, 120 }, SelectedIndex = 1, Width = 65, Margin = new Thickness(0, 0, 4, 3) };
        toolbar.Children.Add(duration);
        toolbar.Children.Add(new TextBlock { Text = "segundos", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 3) });
        var timestamp = new TextBlock { Foreground = Brush("#64748B"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 3) };
        toolbar.Children.Add(timestamp);
        var tabs = new TabControl { Margin = new Thickness(0, 0, 0, 4) };
        content.Children.Add(tabs);
        var note = new TextBlock { Text = "Verde: normal observado · Rojo: problema por revisar · Neutro: carga o datos sin verificar.",
            Foreground = Brush("#64748B"), FontSize = 11, TextWrapping = TextWrapping.Wrap };
        content.Children.Add(note);
        void Show(HealthSnapshot? result)
        {
            int selected = Math.Max(0, tabs.SelectedIndex);
            tabs.Items.Clear();
            timestamp.Text = result is null ? "Sin diagnóstico guardado" : $"Último diagnóstico · {result.Date.LocalDateTime:g}";
            var overview = new StackPanel { Margin = new Thickness(6) };
            tabs.Items.Add(new TabItem { Header = "Componentes", Content = overview });
            var rows = result?.Tiles ?? new[] { "Procesador", "Memoria RAM", "Actividad C:", "Actividad D:", "GPU",
                "Eventos del sistema" }.Select(x => new HealthTile(x, "—", ComputerHealth.Unknown, "Ejecuta el diagnóstico.")).ToArray();
            var table = new DataGrid { ItemsSource = rows, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
CanUserDeleteRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, RowHeight = 27, MaxHeight = 280, MinHeight = 90,
                Margin = new Thickness(0, 0, 0, 4), SelectionMode = DataGridSelectionMode.Single };
            table.Columns.Add(new DataGridTextColumn { Header = "Componente", Binding = new System.Windows.Data.Binding("Name"),
                Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
            table.Columns.Add(new DataGridTextColumn { Header = "Resultado", Binding = new System.Windows.Data.Binding("Value"),
                Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            var statusTemplate = new DataTemplate();
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("State"));
            text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("State") { Converter = new StatusInkConverter() });
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            statusTemplate.VisualTree = text;
            table.Columns.Add(new DataGridTemplateColumn { Header = "Estado", CellTemplate = statusTemplate, Width = new DataGridLength(.8,
                DataGridLengthUnitType.Star) });
            overview.Children.Add(table);
            var detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
Background = Brushes.Transparent, FontSize = 12, MinHeight = 42, MaxHeight = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Text = "Selecciona una fila para ver la explicación." };
            overview.Children.Add(detail);
            table.SelectionChanged += (_, _) => { detail.Text = table.SelectedItem is HealthTile row ? row.Name + " · " +
                row.Detail : "Selecciona una fila para ver la explicación."; };
            if (rows.Length > 0)
                table.SelectedIndex = 0;
            var limitsPanel = new StackPanel { Margin = new Thickness(6) };
            tabs.Items.Add(new TabItem { Header = "Restricciones", Content = limitsPanel });
            LimitDashboard(limitsPanel, result?.Limits, Show);
            var processPanel = new StackPanel { Margin = new Thickness(6) };
            tabs.Items.Add(new TabItem { Header = "Procesos", Content = processPanel });
            var processText = result is null ? "Sin diagnóstico" : string.Join(Environment.NewLine,
new[] { "CPU (aprox.)" }.Concat(result.CpuProcesses).Concat(new[] { "", "RAM residente" }).Concat(result.MemoryProcesses).Concat(new[] { "",
                "E/S total (no por unidad)" }).Concat(result.IoProcesses ?? []));
            processPanel.Children.Add(ReadBox(processText));
            var resource = new Button { Content = "Abrir Monitor de recursos (archivos y unidades)",
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            resource.Click += (_, _) => { try { WindowsQuery.Open("resmon.exe"); } catch (Exception ex) { status.Text = ex.Message; } };
            processPanel.Children.Add(resource);
            var findings = new StackPanel { Margin = new Thickness(6) };
            tabs.Items.Add(new TabItem { Header = "Hallazgos", Content = findings });
            findings.Children.Add(ReadBox(result is null ? "Sin diagnóstico" : string.Join(Environment.NewLine, result.Findings)));
            var detailPanel = new StackPanel { Margin = new Thickness(6) };
            tabs.Items.Add(new TabItem { Header = "Sensores y eventos", Content = detailPanel });
            detailPanel.Children.Add(ReadBox(result is null ? "Sin diagnóstico" : string.Join(Environment.NewLine + Environment.NewLine, result.Details)));
            if (result?.Series is { Length: > 0 } series)
            {
                var metrics = new StackPanel { Margin = new Thickness(6) };
                tabs.Items.Add(new TabItem { Header = "Mediciones", Content = metrics });
                metrics.Children.Add(MakeGrid(series.Select(s => new { Indicador = s.Name, Validas = s.Values.Count(v => v.HasValue),
Minimo = s.Values.Where(v => v.HasValue).DefaultIfEmpty().Min(), Promedio = s.Average, Maximo = s.Peak }).ToArray(), [("Indicador", "Indicador"),
                    ("Válidas", "Validas"), ("Mínimo", "Minimo"), ("Promedio", "Promedio"), ("Máximo", "Maximo")]));
            }
            tabs.SelectedIndex = Math.Min(selected, tabs.Items.Count - 1);
        }
        TextBox ReadBox(string value) => new()
        {
            Text = value,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MinHeight = 100,
            MaxHeight = 280,
            Padding = new Thickness(6)
        };
        run.Click += async (_, _) =>
        {
            if (OperationActive)
                return;
            int seconds = duration.SelectedItem is int value ? value : 30;
            await RunDiagnostic("Diagnóstico general del equipo", async token =>
            {
                var progress = new Progress<(int Done, int Total, string Stage)>(p =>
                    { if (!token.IsCancellationRequested) ReportProgress(p.Done, p.Total, p.Stage); });
                var result = await Task.Run(() => ComputerHealth.Capture(token, progress, seconds), token);
                Show(result);
                status.Text = "Diagnóstico completado. Revisa los componentes, restricciones y hallazgos.";
            }, deferDuringGaming: true);
        };
        try
        {
            Show(ComputerHealth.Last());
        }
        catch { Show(null); }
    }
    private sealed class StatusInkConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Brush(HealthColor(value as string ?? ComputerHealth.Unknown));
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            System.Windows.Data.Binding.DoNothing;
    }
}
