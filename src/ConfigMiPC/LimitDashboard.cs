using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConfigMiPC.Modules;
using ConfigMiPC.Core;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private void LimitDashboard(Panel parent,LimitSnapshot? result,Action<HealthSnapshot> refresh)
    {
        var wrap=OverviewCard(parent,"Aprovechamiento del hardware");
        OverviewText(wrap,"Restricciones configuradas, capacidad reconocida y posibles mejoras. No se eliminan protecciones del fabricante.",13);
        PowerLimitChange? pending=null;
        try{pending=PowerLimitReview.Pending();}catch{OverviewText(wrap,"Registro de recuperación no disponible. No aplicar cambios.");}
        if(pending is not null)
        {
            OverviewText(wrap,$"Recuperación disponible · CPU con corriente: {pending.Previous}% → {pending.Applied}%. Plan {pending.Plan}.",13);
            var undo=new Button{Content="Restaurar límite anterior de CPU",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,8)};wrap.Children.Add(undo);
            undo.Click+=async(_,_)=>{
                if(OperationActive||MessageBox.Show(this,"¿Restaurar el valor anterior registrado del plan original?","Restaurar",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                await RunDiagnostic("Restaurando ajuste de CPU",async token=>{
                    await Task.Run(()=>PowerLimitReview.Restore(token),token);
                    var snapshot=await Task.Run(()=>ComputerHealth.Capture(token),token);
                    refresh(snapshot);status.Text="Configuración anterior restaurada y nueva medición guardada.";
                },deferDuringGaming:true);
            };
        }
        if(result is null){OverviewText(wrap,"Ejecuta el diagnóstico general para identificar restricciones. No se aplican cambios sin autorización.");return;}
        var count=result.Findings.Count(x=>x.State==HardwareLimits.Configured);
        var possible=result.Findings.Count(x=>x.State==HardwareLimits.Possible);
        var unknown=result.Findings.Count(x=>x.State==HardwareLimits.Unknown);
        OverviewText(wrap,$"{count} restricciones configuradas · {possible} puntos por revisar · {unknown} sin comprobar",16);
        var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};cards.SizeChanged+=(_,_)=>{int c=cards.ActualWidth>=1100?3:2;if(cards.Columns!=c)cards.Columns=c;};wrap.Children.Add(cards);
        foreach(var f in result.Findings)
        {
            var color=f.State switch{HardwareLimits.Configured=>"#C2410C",HardwareLimits.Possible=>"#A16207",HardwareLimits.Clear=>"#15803D",HardwareLimits.Info=>"#2563EB",_=>"#64748B"};
            var tile=new StackPanel();
            cards.Children.Add(new Border{Background=Brush("#F8FAFC"),BorderBrush=Brush("#DCE3EC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Margin=new Thickness(0,0,6,6),Child=tile});
            tile.Children.Add(new Border{Height=3,Background=Brush(color),CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,0,6)});
            OverviewText(tile,f.Name,14);
            tile.Children.Add(new TextBox{Text=f.Value,IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap,FontSize=18,FontWeight=FontWeights.SemiBold});
            tile.Children.Add(new TextBlock{Text=f.State,Foreground=Brush(color),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,4)});
            OverviewText(tile,f.Detail,12);
        }
        var actions=new WrapPanel{Margin=new Thickness(0,5,0,5)};wrap.Children.Add(actions);
        void Link(string label,Action action){var b=new Button{Content=label,Margin=new Thickness(0,0,5,5)};b.Click+=(_,_)=>{try{action();}catch(Exception ex){status.Text=ex.Message;}};actions.Children.Add(b);}
        if(pending is null&&PowerLimitReview.CanApply(result.Power))
        {
            var expected=result.Power!;
            var fix=new Button{Content=$"Revisar ajuste CPU: {expected.Ac}% → 100%",Background=Brush("#1D4ED8"),Foreground=Brushes.White,Margin=new Thickness(0,0,5,5)};actions.Children.Add(fix);
            fix.Click+=async(_,_)=>{
                if(OperationActive)return;
                if(MessageBox.Show(this,$"¿Cambiar solo el máximo de CPU con corriente del plan {expected.Plan} de {expected.Ac}% a 100%? Puede aumentar temperatura, ruido y consumo. No cambian batería, mínimo, voltajes ni protecciones. Si el límite se configuró por problemas térmicos, conserva el valor.","Autorizar ajuste reversible",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                await RunDiagnostic("Ajustando máximo de CPU con corriente",async token=>{
                    await Task.Run(()=>PowerLimitReview.Apply(expected,token),token);
                    var snapshot=await Task.Run(()=>ComputerHealth.Capture(token),token);
                    refresh(snapshot);status.Text="Valor máximo verificado y diagnóstico actualizado; compara rendimiento bajo carga equivalente.";
                },deferDuringGaming:true);
            };
        }
        Link("Energía de Windows",()=>WindowsQuery.Open("ms-settings:powersleep"));
        Link("Gráficos por aplicación",()=>WindowsQuery.Open("ms-settings:display-advancedgraphics"));
        Link("Pantalla avanzada",()=>WindowsQuery.Open("ms-settings:display-advanced"));
        Link("Memoria virtual / sistema",()=>WindowsQuery.Open("SystemPropertiesAdvanced.exe"));
        Link("Revisar arranque (MSConfig)",()=>WindowsQuery.Open("msconfig.exe"));
        OverviewText(wrap,"Los accesos oficiales son de revisión manual. No se cambian BCD, BIOS, FPS, memoria virtual, frecuencias ni voltajes automáticamente. Verificación del ajuste no demuestra una mejora de FPS.",12);
    }
}
