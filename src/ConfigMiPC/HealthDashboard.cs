using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private static string HealthColor(string state)=>state switch
    {
        ComputerHealth.Normal=>"#15803D",ComputerHealth.Review=>"#A16207",ComputerHealth.High=>"#C2410C",
        ComputerHealth.Critical=>"#B91C1C",_=>"#64748B"
    };
    private void HealthDashboard()
    {
        var section=OverviewCard(content,"Diagnóstico general del equipo");
        var header=new WrapPanel{Margin=new Thickness(0,4,0,8)};section.Children.Add(header);
        var run=new Button{Content="Ejecutar diagnóstico general",Background=Brush("#1D4ED8"),Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,0,12,0)};
        header.Children.Add(run);
        var duration=new ComboBox{Width=105,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,ItemsSource=new[]{3,30,60,120},SelectedIndex=1,ToolTip="Duración del muestreo en segundos; las consultas adicionales pueden tardar más."};header.Children.Add(duration);
        header.Children.Add(new TextBlock{Text="segundos",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});
        var timestamp=new TextBox{IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};header.Children.Add(timestamp);
        var monitor=new Button{Content="Monitorizar en vivo",Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};header.Children.Add(monitor);
        var livePanel=new StackPanel();section.Children.Add(livePanel);
        var output=new StackPanel();section.Children.Add(output);
        monitor.Click+=async(_,_)=>{
            if(OperationActive)return;
            int seconds=duration.SelectedItem is int selected?Math.Max(30,selected):60;
            livePanel.Children.Clear();
            var frame=OverviewCard(livePanel,"Monitor temporal · CPU, RAM y discos");
            var readout=new TextBlock{Text="Iniciando...",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,5)};frame.Children.Add(readout);
            var canvas=new Canvas{Width=480,Height=100,ClipToBounds=true,Background=Brush("#F8FAFC")};
            var graph=new Viewbox{Height=100,Stretch=Stretch.Uniform,Child=canvas};frame.Children.Add(graph);
            for(int i=0;i<=4;i++)canvas.Children.Add(new System.Windows.Shapes.Line{X1=0,X2=480,Y1=i*25,Y2=i*25,Stroke=Brush("#DCE3EC"),StrokeThickness=1});
            string[] labels=["CPU","RAM","C:","D:"];string[] colors=["#2563EB","#15803D","#C2410C","#7C3AED"];
            var paths=new Dictionary<string,System.Windows.Shapes.Path>();
            for(int i=0;i<labels.Length;i++){var path=new System.Windows.Shapes.Path{Stroke=Brush(colors[i]),StrokeThickness=1.5};paths[labels[i]]=path;canvas.Children.Add(path);}
            var legend=new WrapPanel();frame.Children.Add(legend);
            for(int i=0;i<labels.Length;i++)legend.Children.Add(new TextBlock{Text=labels[i],Foreground=Brush(colors[i]),Margin=new Thickness(0,3,12,3)});
            OverviewText(frame,"Medición de solo lectura. No ejecuta consultas WMI, pruebas de estrés ni cambios. Puedes cancelarla en la barra inferior.",12);
            await RunDiagnostic("Monitor temporal de rendimiento",async token=>{
                var live=new Progress<MetricSeries[]>(values=>{
                    if(token.IsCancellationRequested)return;
                    readout.Text=string.Join("  ·  ",values.Select(s=>$"{s.Name}: {s.Values.LastOrDefault()?.ToString("N1")??"—"} %"));
                    foreach(var s in values)
                    {
                        var geometry=new StreamGeometry();
                        using(var ctx=geometry.Open())
                        {
                            bool drawing=false;
                            for(int j=0;j<s.Values.Length;j++)
                            {
                                if(s.Values[j] is not double value){drawing=false;continue;}
                                var point=new Point(j*480d/Math.Max(1,seconds-1),100-Math.Clamp(value,0,100));
                                if(drawing)ctx.LineTo(point,true,false);else{ctx.BeginFigure(point,false,false);drawing=true;}
                            }
                        }
                        geometry.Freeze();paths[s.Name].Data=geometry;
                    }
                    ReportProgress(values[0].Values.Length,seconds,"Monitorizando rendimiento");
                });
                var reading=await Task.Run(()=>PerformanceReview.Capture(token,seconds,live:live),token);
                OverviewText(frame,string.Join(Environment.NewLine,reading.Findings),12);
                status.Text="Monitorización finalizada; resultados guardados en mediciones comparables.";
            });
        };
        void Show(HealthSnapshot? result)
        {
            output.Children.Clear();
            timestamp.Text=result is null?"Sin diagnóstico general registrado":$"Última medición: {result.Date.LocalDateTime:g} · captura manual";
            OverviewText(output,"Verde: normal en la medición · Ámbar: revisar · Naranja: carga alta · Rojo: alerta · Gris: sin datos o sin criterio de salud.",12);
            if(result is null)
            {
                OverviewText(output,"Pulsa el botón para medir componentes, identificar los procesos que más consumen recursos y consultar problemas registrados. No se modificará Windows.");
                var empty=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};output.Children.Add(empty);
                foreach(var name in new[]{"Procesador","Memoria RAM","Actividad de discos","GPU","Salud física","Eventos de Windows"})
                    HealthCard(empty,new(name,"Pendiente",ComputerHealth.Unknown,"Ejecuta el diagnóstico."));
                LimitDashboard(output,null,Show);
                return;
            }
            var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};cards.SizeChanged+=(_,_)=>{var cols=cards.ActualWidth>=1350?4:cards.ActualWidth>=950?3:2;if(cards.Columns!=cols)cards.Columns=cols;};output.Children.Add(cards);
            foreach(var t in result.Tiles)HealthCard(cards,t);
            if(result.Series is {Length:>0})AddMetricCharts(output,result.Series);
            LimitDashboard(output,result.Limits,Show);
            var processesExpander=new Expander{Header="Procesos y aplicaciones · CPU, RAM y E/S",IsExpanded=false,Margin=new Thickness(0,4,0,4)};output.Children.Add(processesExpander);
            var processPanel=new StackPanel();processesExpander.Content=processPanel;
            var processes=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};processPanel.Children.Add(processes);
            var cpu=OverviewCard(processes,"Procesos · mayor CPU (aprox.)");OverviewText(cpu,result.CpuProcesses.Length==0?"Sin datos":string.Join(Environment.NewLine,result.CpuProcesses),13);
            var ram=OverviewCard(processes,"Aplicaciones · suma de RAM residente");OverviewText(ram,result.MemoryProcesses.Length==0?"Sin datos":string.Join(Environment.NewLine,result.MemoryProcesses),13);
            var io=OverviewCard(processPanel,"Procesos · E/S total (no por unidad)");OverviewText(io,result.IoProcesses is {Length:>0}?string.Join(Environment.NewLine,result.IoProcesses):"Sin datos de E/S comparables.",12);
            var resmon=new Button{Content="Identificar archivos y unidad en Monitor de recursos",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,1,0,2)};resmon.Click+=(_,_)=>{try{ConfigMiPC.Core.WindowsQuery.Open("resmon.exe");}catch(Exception ex){status.Text=ex.Message;}};processPanel.Children.Add(resmon);
            OverviewText(processPanel,"E/S de procesos incluye operaciones no atribuibles exclusivamente a discos. Procesos agrupados por nombre; la suma de RAM puede contar memoria compartida varias veces. ConfigMiPC también consume recursos durante la medición.",12);
            var issues=OverviewCard(output,"Hallazgos y recomendaciones");
            OverviewText(issues,result.Findings.Length==0?"Sin hallazgos en el alcance medido.":string.Join(Environment.NewLine,result.Findings),13);
            var detail=new Expander{Header="Detalles técnicos, sensores y eventos",Margin=new Thickness(0,6,0,0)};var panel=new StackPanel();detail.Content=panel;
            OverviewText(panel,string.Join(Environment.NewLine+Environment.NewLine,result.Details),13);output.Children.Add(detail);
            OverviewText(output,"No es un certificado de salud. La carga alta puede ser normal durante trabajo intenso; un estado sin datos no equivale a un componente sano. No se realizan pruebas de estrés ni reparaciones.",12);
        }
        run.Click+=async(_,_)=>{
            if(OperationActive)return;
            int seconds=duration.SelectedItem is int selected?selected:30;
            await RunDiagnostic("Diagnóstico general del equipo",async token=>{
                var progress=new Progress<(int Done,int Total,string Stage)>(p=>{if(!token.IsCancellationRequested)ReportProgress(p.Done,p.Total,p.Stage);});
                var result=await Task.Run(()=>ComputerHealth.Capture(token,progress,seconds),token);
                Show(result);status.Text="Diagnóstico general completado. Revisa las alertas y los datos no disponibles.";
            },deferDuringGaming:true);
        };
        try{Show(ComputerHealth.Last());}catch{Show(null);}
    }
    private void AddMetricCharts(Panel parent,MetricSeries[] series)
    {
        var panel=OverviewCard(parent,"Historial de la captura · uso por segundo");
        var exp=new Expander{Header="Ver curvas de CPU, RAM y discos",IsExpanded=false};panel.Children.Add(exp);
        var charts=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};exp.Content=charts;
        foreach(var s in series.Where(x=>x.Name is "CPU" or "RAM" or "C:" or "D:"))
        {
            var chart=OverviewCard(charts,s.Name);
            OverviewText(chart,$"Promedio {s.Average?.ToString("N1")??"—"}% · máximo {s.Peak?.ToString("N1")??"—"}%",12);
            var canvas=new Canvas{Width=280,Height=64,ClipToBounds=true};
            var view=new Viewbox{Stretch=Stretch.Uniform,Height=64,Child=canvas};chart.Children.Add(view);
            for(int j=0;j<=4;j++)canvas.Children.Add(new System.Windows.Shapes.Line{X1=0,Y1=j*16,X2=280,Y2=j*16,Stroke=Brush("#E2E8F0"),StrokeThickness=1});
            for(int i=1;i<s.Values.Length;i++)
            {
                if(s.Values[i-1] is not double a||s.Values[i] is not double b)continue;
                double x=280d/Math.Max(1,s.Values.Length-1);
                canvas.Children.Add(new System.Windows.Shapes.Line{X1=(i-1)*x,Y1=64-64*Math.Clamp(a,0,100)/100,X2=i*x,Y2=64-64*Math.Clamp(b,0,100)/100,Stroke=Brush(s.Name=="C:"?"#C2410C":"#2563EB"),StrokeThickness=1.5});
            }
        }
    }
    private void HealthCard(Panel parent,HealthTile t)
    {
        var card=new StackPanel();
        parent.Children.Add(new Border{Background=Brush("#FFFFFF"),BorderBrush=Brush("#DCE3EC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(7),Margin=new Thickness(0,0,5,5),VerticalAlignment=VerticalAlignment.Top,Child=card});
        var color=HealthColor(t.State);
        card.Children.Add(new Border{Background=Brush(color),Height=3,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,0,3)});
        OverviewText(card,t.Name,12);
        card.Children.Add(new TextBox{Text=t.Value,IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,FontSize=19,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Brush(color)});
        card.Children.Add(new TextBlock{Text=t.State,Foreground=Brush(color),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,3,0,4)});
        if(t.Percent is double p&&double.IsFinite(p))card.Children.Add(new ProgressBar{Minimum=0,Maximum=100,Value=Math.Clamp(p,0,100),Height=5,Foreground=Brush(color),Background=Brush("#E2E8F0"),Margin=new Thickness(0,4,0,5)});
        var details=new Expander{Header="Detalle",IsExpanded=false,FontSize=11,ToolTip=t.Detail};var info=new StackPanel();OverviewText(info,t.Detail,12);details.Content=info;card.Children.Add(details);
    }
}
