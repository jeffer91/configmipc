using System.Windows;
using System.Windows.Controls;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private TextBox QueryBox()
    {
        var output=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.NoWrap,MinHeight=170,MaxHeight=480,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,8,0,12)};
        content.Children.Add(output);return output;
    }
    private void QueryButton(string label,TextBox output,Func<CancellationToken,Task<string>> query)=>AddAsyncButton(label,async()=>await RunDiagnostic(label+"...",async token=>output.Text=await query(token)));
    private void SettingsLink(string text,string uri)=>AddButton(text,()=>WindowsQuery.Open(uri));
    private void OptimizationWorkspace()
    {
        var panel=new StackPanel();content.Children.Add(panel);
        void Show(HealthSnapshot? result){panel.Children.Clear();LimitDashboard(panel,result?.Limits,Show);}
        Show(ComputerHealth.Last());
        AddButton("Ir al diagnóstico general",()=>NavigateRoute(new("Diagnóstico",15)));
    }
    private void PerformanceView()=>HealthDashboard();
    private void AdditionalPerformanceQueries()
    {
        AddText("Consultas adicionales de Windows",15,true);
        var output=QueryBox();QueryButton("Medir recursos",output,PerformanceService.Snapshot);
        AddButton("Cancelar consulta",()=>diagnostic?.Cancel());
        AddText("Temperaturas, latencia y GPU dependen de sensores y controladores. Para datos continuos activa el monitor en Inicio.");
        SettingsLink("Abrir configuración de gráficos","ms-settings:display-advancedgraphics");
    }
    private void ProfilesView()
    {
        var p=ProfileService.Load();
        AddText("Perfil actual: "+p.Name,19,true);
        AddText("Gaming y Multimedia posponen auditorías intensivas de Guardian mientras estén seleccionados. Los demás perfiles conservan la vigilancia adaptativa por juego, carga alta y batería baja. No se cambian prioridades ni se realiza overclocking.");
        var picker=new ComboBox{ItemsSource=ProfileService.Names,SelectedItem=p.Name,Margin=new Thickness(0,8,0,8)};content.Children.Add(picker);
        var output=QueryBox();QueryButton("Listar planes de energía disponibles",output,ProfileService.Plans);
        QueryButton("Consultar plan activo",output,ProfileService.Active);
        var id=RuleInput("GUID opcional de un plan existente; vacío conserva el plan de Windows");
        AddAsyncButton("Guardar perfil",async()=>{
            if(picker.SelectedItem is not string name)return;
            var plan=id.Text.Trim();
            if(System.Windows.MessageBox.Show(this,$"¿Activar perfil {name}? "+(plan.Length>0?$"Se solicitará el plan {plan}. Se registrará el plan anterior.":"Se conservará el plan de energía."),"Perfil",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic("Guardando perfil...",async token=>{await ProfileService.Apply(name,plan,token);output.Text="Perfil guardado: "+name+(plan.Length==0?" · energía sin cambios":" · plan activo comprobado");});
        });
        AddAsyncButton("Restaurar último plan de energía",async()=>{
            if(System.Windows.MessageBox.Show(this,"¿Restaurar el plan anterior si el actual sigue siendo el aplicado por ConfigMiPC?","Restaurar",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic("Restaurando plan...",async token=>{await ProfileService.Restore(token);output.Text="Plan anterior comprobado.";});
        });
        SettingsLink("Preferencias de GPU por aplicación (Windows)","ms-settings:display-advancedgraphics");
        SettingsLink("Opciones de energía y batería","ms-settings:powersleep");
    }
    private void StartupView()
    {
        AddText("Inventario de inicio de Windows. No se modifican servicios, controladores, antivirus ni entradas de terceros directamente. Habilita o deshabilita aplicaciones no esenciales desde la pantalla oficial.");
        var output=QueryBox();QueryButton("Consultar aplicaciones de inicio",output,StartupService.Read);
        SettingsLink("Administrar aplicaciones de inicio en Windows","ms-settings:startupapps");
        AddText("Guardian dispone de su propio control de inicio automático en el módulo 05.");
        AddButton("Ir a Guardian",()=>menu.SelectedIndex=4);
    }
    private void DriversView()
    {
        AddText("Revisa versión, fabricante, fecha y firma registrada de controladores. No descarga controladores ni actualiza BIOS automáticamente.");
        var output=QueryBox();QueryButton("Consultar controladores y dispositivos",output,DriverService.Read);
        SettingsLink("Abrir Windows Update","ms-settings:windowsupdate");
        SettingsLink("Consultar actualizaciones opcionales","ms-settings:windowsupdate-optionalupdates");
        SettingsLink("NVIDIA: sitio oficial","https://www.nvidia.com/Download/index.aspx");
        SettingsLink("Intel: sitio oficial","https://www.intel.com/content/www/us/en/download-center/home.html");
        AddText("Comprueba el modelo exacto del equipo y la compatibilidad antes de instalar.");
    }
    private void SecurityView()
    {
        AddText("Diagnóstico de solo lectura. No desactiva Defender, firewall, actualizaciones, cifrado ni memoria virtual. No muestra claves de recuperación.");
        var output=QueryBox();QueryButton("Consultar estado de seguridad",output,SecurityService.Read);
        SettingsLink("Abrir Seguridad de Windows","windowsdefender:");
        SettingsLink("Abrir Windows Update","ms-settings:windowsupdate");
        SettingsLink("Revisar activación","ms-settings:activation");
        AddText("Los datos inaccesibles se indican como no disponibles; no se eleva toda la aplicación ni se interpreta un servicio detenido como fallo por sí solo.");
    }
}
