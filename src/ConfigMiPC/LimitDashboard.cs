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
            OverviewText(wrap,$"Recuperación disponible · {PowerLimitReview.ChangeLabel(pending)}: {pending.Previous} → {pending.Applied}"+(pending.Kind=="boost"?" (modo).":" %.")+$" Plan {pending.Plan}.",13);
            var undo=new Button{Content="Restaurar ajuste anterior de CPU",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,8)};wrap.Children.Add(undo);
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
        OverviewText(wrap,"Resultado de la última captura · la ausencia de una restricción conocida no garantiza capacidad máxima.",12);
        var overview=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};wrap.Children.Add(overview);
        foreach(var entry in new[]{("Configuradas",count,"#C2410C"),("Por revisar",possible,"#A16207"),("No comprobadas",unknown,"#64748B")})
        {
            var cell=new StackPanel();overview.Children.Add(new Border{Background=Brush("#F1F5F9"),CornerRadius=new CornerRadius(7),Margin=new Thickness(0,4,6,6),Padding=new Thickness(10),Child=cell});
            OverviewText(cell,entry.Item1,12);
            cell.Children.Add(new TextBox{Text=entry.Item2.ToString(),FontSize=26,FontWeight=FontWeights.SemiBold,Foreground=Brush(entry.Item3),IsReadOnly=true,Background=Brushes.Transparent,BorderThickness=new Thickness(0)});
        }
        var details=new Expander{Header="Ver comprobaciones por componente",IsExpanded=false,Margin=new Thickness(0,3,0,6)};wrap.Children.Add(details);
        var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};cards.SizeChanged+=(_,_)=>{int c=cards.ActualWidth>=1350?4:cards.ActualWidth>=950?3:2;if(cards.Columns!=c)cards.Columns=c;};details.Content=cards;
        foreach(var f in result.Findings)
        {
            var color=f.State switch{HardwareLimits.Configured=>"#C2410C",HardwareLimits.Possible=>"#A16207",HardwareLimits.Clear=>"#15803D",HardwareLimits.Info=>"#2563EB",_=>"#64748B"};
            var tile=new StackPanel();
            cards.Children.Add(new Border{Background=Brush("#F8FAFC"),BorderBrush=Brush("#DCE3EC"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(6),Margin=new Thickness(0,0,5,5),Child=tile});
            tile.Children.Add(new Border{Height=3,Background=Brush(color),CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,0,6)});
            OverviewText(tile,f.Name,14);
            tile.Children.Add(new TextBox{Text=f.Value,IsReadOnly=true,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap,FontSize=18,FontWeight=FontWeights.SemiBold});
            tile.Children.Add(new TextBlock{Text=f.State,Foreground=Brush(color),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,4)});
            var explanation=new Expander{Header="Detalle",IsExpanded=false,FontSize=11,ToolTip=f.Detail};var info=new StackPanel();OverviewText(info,f.Detail,12);explanation.Content=info;tile.Children.Add(explanation);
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
                    try{
                        await Task.Run(()=>PowerLimitReview.Apply(expected,token),token);
                        var snapshot=await Task.Run(()=>ComputerHealth.Capture(token),token);
                        refresh(snapshot);status.Text="Valor máximo verificado y diagnóstico actualizado; compara rendimiento bajo carga equivalente.";
                    }catch{var last=ComputerHealth.Last();if(last is not null)refresh(last);throw;}
                },deferDuringGaming:true);
            };
        }
        if(pending is null&&PowerLimitReview.CanApplyBoost(result.Power))
        {
            var expected=result.Power!;
            var boost=new Button{Content="Habilitar Turbo de CPU con corriente",Background=Brush("#1D4ED8"),Foreground=Brushes.White,Margin=new Thickness(0,0,5,5)};actions.Children.Add(boost);
            boost.Click+=async(_,_)=>{
                if(OperationActive)return;
                if(MessageBox.Show(this,"El plan activo tiene Turbo deshabilitado. ¿Cambiar solo el modo con corriente de 0 a 1? Puede aumentar temperatura, ruido y consumo. No cambia batería, voltajes, potencia ni protecciones térmicas. Si se deshabilitó por temperatura, conserva el ajuste.","Autorizar ajuste reversible",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                await RunDiagnostic("Habilitando Turbo de CPU con corriente",async token=>{
                    try{
                        await Task.Run(()=>PowerLimitReview.ApplyBoost(expected,token),token);
                        var snapshot=await Task.Run(()=>ComputerHealth.Capture(token),token);
                        refresh(snapshot);status.Text="Modo Turbo verificado y nueva captura guardada. Compara frecuencias bajo carga equivalente.";
                    }catch{var last=ComputerHealth.Last();if(last is not null)refresh(last);throw;}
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
