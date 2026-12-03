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
        foreach(var entry in new[]{("Configuradas",count,"#B91C1C"),("Por revisar",possible,"#B91C1C"),("No comprobadas",unknown,"#64748B")})
        {
            var cell=new StackPanel();overview.Children.Add(new Border{Background=Brush("#F1F5F9"),CornerRadius=new CornerRadius(7),Margin=new Thickness(0,4,6,6),Padding=new Thickness(5),Child=cell});
            OverviewText(cell,entry.Item1,12);
            cell.Children.Add(new TextBox{Text=entry.Item2.ToString(),FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Brush(entry.Item3),IsReadOnly=true,Background=Brushes.Transparent,BorderThickness=new Thickness(0)});
        }
        var details=new Expander{Header="Ver comprobaciones por componente",IsExpanded=false,Margin=new Thickness(0,2,0,3)};wrap.Children.Add(details);
        var list=new StackPanel();details.Content=list;
        var table=new DataGrid{ItemsSource=result.Findings,AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,RowHeight=27,MaxHeight=220,Margin=new Thickness(0,2,0,2)};
        table.Columns.Add(new DataGridTextColumn{Header="Componente",Binding=new System.Windows.Data.Binding("Name"),Width=new DataGridLength(1.1,DataGridLengthUnitType.Star)});
        table.Columns.Add(new DataGridTextColumn{Header="Medición",Binding=new System.Windows.Data.Binding("Value"),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        table.Columns.Add(new DataGridTextColumn{Header="Estado",Binding=new System.Windows.Data.Binding("State"),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        list.Children.Add(table);
        var detail=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontSize=12,BorderThickness=new Thickness(0),Background=Brushes.Transparent,MinHeight=45,MaxHeight=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};list.Children.Add(detail);
        table.SelectionChanged+=(_,_)=>{
            if(table.SelectedItem is LimitFinding item){detail.Text=item.Detail;detail.Foreground=Brush(item.State switch{HardwareLimits.Configured or HardwareLimits.Possible=>"#B91C1C",HardwareLimits.Clear=>"#15803D",_=>"#64748B"});}
        };
        if(result.Findings.Length>0)table.SelectedIndex=0;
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
                        var snapshot=await Task.Run(()=>ComputerHealth.Capture(token,seconds:30),token);
                        refresh(snapshot);status.Text="Valor máximo verificado y nueva captura de 30 s; compara condiciones equivalentes en Mediciones comparables.";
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
                        var snapshot=await Task.Run(()=>ComputerHealth.Capture(token,seconds:30),token);
                        refresh(snapshot);status.Text="Modo Turbo verificado y captura de 30 s guardada. Compara frecuencias bajo carga equivalente.";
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
