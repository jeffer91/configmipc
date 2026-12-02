using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private void ApplyLightStyles()
    {
        var button=new Style(typeof(Button));
        button.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#FFFFFF")));
        button.Setters.Add(new Setter(Control.ForegroundProperty,Brush("#172033")));
        button.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#CBD5E1")));
        button.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(12,8,12,8)));
        button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,34d));
        Resources[typeof(Button)]=button;
        var grid=new Style(typeof(DataGrid));
        grid.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.White));
        grid.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#DCE3EC")));
        grid.Setters.Add(new Setter(DataGrid.AlternatingRowBackgroundProperty,Brush("#F4F7FB")));
        grid.Setters.Add(new Setter(DataGrid.GridLinesVisibilityProperty,DataGridGridLinesVisibility.Horizontal));
        grid.Setters.Add(new Setter(DataGrid.HorizontalGridLinesBrushProperty,Brush("#E2E8F0")));
        Resources[typeof(DataGrid)]=grid;
    }
    private void GroupGuardianSections()
    {
        var headings=new Dictionary<string,string>{
            ["Gaming"]="Gaming y compatibilidad",["Diagnóstico rápido de rendimiento"]="Rendimiento",
            ["Inicio automático del usuario"]="Inicio de Windows",["Hábitos de actividad y horarios sugeridos"]="Hábitos",
            ["Último uso observado de programas"]="Uso y desinstalación de programas",
            ["Bandeja de recomendaciones (últimos 30 días; hasta 200)"]="Recomendaciones y archivos"
        };
        var children=content.Children.Cast<UIElement>().ToArray();
        var starts=children.Select((node,index)=>(node,index)).Where(x=>x.node is TextBox t&&headings.ContainsKey(t.Text)).ToArray();
        for(int i=starts.Length-1;i>=0;i--)
        {
            int start=starts[i].index,end=i+1<starts.Length?starts[i+1].index:children.Length;
            var title=headings[((TextBox)starts[i].node).Text];
            var panel=new StackPanel{Margin=new Thickness(10)};
            for(int n=start;n<end;n++){content.Children.Remove(children[n]);panel.Children.Add(children[n]);}
            content.Children.Insert(start,new Expander{Header=title,Content=panel,IsExpanded=title=="Gaming y compatibilidad"&&Modules.GamingSession.Active(),Margin=new Thickness(0,6,0,8)});
        }
    }
    private void CopyVisibleSummary()
    {
        var lines=new List<string>();
        void Visit(DependencyObject node)
        {
            if(node is UIElement element&&element.Visibility!=Visibility.Visible)return;
            if(node is Expander expander&&!expander.IsExpanded)return;
            if(node is DataGrid)return; // Rows can be copied separately with Ctrl+C.
            if(node is TextBox input)
            {
                if(input.IsReadOnly&&!string.IsNullOrWhiteSpace(input.Text))lines.Add(input.Text);
                return;
            }
            if(node is TextBlock text)
            {
                if(!string.IsNullOrWhiteSpace(text.Text))lines.Add(text.Text);
                return;
            }
            foreach(var child in LogicalTreeHelper.GetChildren(node))
                if(child is DependencyObject dependency)Visit(dependency);
        }
        Visit(content);
        if(!string.IsNullOrWhiteSpace(status.Text))lines.Add("Estado: "+status.Text);
        if(lines.Count==0){status.Text="No hay texto de resumen para copiar.";return;}
        System.Windows.Clipboard.SetText(string.Join(Environment.NewLine,lines));
        status.Text="Resumen copiado. Las tablas se copian seleccionando filas con Ctrl+C.";
    }
}
