using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ConfigMiPC;

public sealed partial class MainWindow
{
    private void ApplyLightStyles()
    {
        var button = new Style(typeof(Button));
        button.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#FFFFFF")));
        button.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#172033")));
        button.Setters.Add(new Setter(Control.BorderBrushProperty, Brush("#CBD5E1")));
        button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
        button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 28d));
        button.Setters.Add(new Setter(Control.TemplateProperty, RoundedButtonTemplate()));
        Resources[typeof(Button)] = button;
        var grid = new Style(typeof(DataGrid));
        grid.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
        grid.Setters.Add(new Setter(Control.BorderBrushProperty, Brush("#DCE3EC")));
        grid.Setters.Add(new Setter(DataGrid.AlternatingRowBackgroundProperty, Brush("#F4F7FB")));
        grid.Setters.Add(new Setter(DataGrid.GridLinesVisibilityProperty, DataGridGridLinesVisibility.Horizontal));
        grid.Setters.Add(new Setter(DataGrid.HorizontalGridLinesBrushProperty, Brush("#E2E8F0")));
        Resources[typeof(DataGrid)] = grid;
    }
    // Botones redondeados en toda la aplicación, con respuesta al pasar el ratón y al estar deshabilitados.
    private static ControlTemplate RoundedButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "root");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .8, "root"));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45, "root"));
        template.Triggers.Add(disabled);
        return template;
    }
    private void CopyVisibleSummary()
    {
        var lines = new List<string>();
        void Visit(DependencyObject node)
        {
            if (node is UIElement element && element.Visibility != Visibility.Visible)
                return;
            if (node is Expander expander && !expander.IsExpanded)
                return;
            if (node is DataGrid)
                return; // Rows can be copied separately with Ctrl+C.
            if (node is TextBox input)
            {
                if (input.IsReadOnly && !string.IsNullOrWhiteSpace(input.Text))
                    lines.Add(input.Text);
                return;
            }
            if (node is TextBlock text)
            {
                if (!string.IsNullOrWhiteSpace(text.Text))
                    lines.Add(text.Text);
                return;
            }
            foreach (var child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject dependency)
                    Visit(dependency);
        }
        Visit(PreviewVisible ? previewPanel : content);
        if (!string.IsNullOrWhiteSpace(status.Text))
            lines.Add("Estado: " + status.Text);
        if (lines.Count == 0)
        {
            status.Text = "No hay texto de resumen para copiar.";
            return;
        }
        System.Windows.Clipboard.SetText(string.Join(Environment.NewLine, lines));
        if (!OperationActive)
            status.Text = "Resumen copiado. Las tablas se copian seleccionando filas con Ctrl+C.";
    }
}
