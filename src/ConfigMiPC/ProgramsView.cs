using ConfigMiPC.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private void ProgramsView()
    {
        AddProgramInstaller();
    }
    private void DownloadsView()
    {
        AddText("Almacenamiento personal",22,true);
        AddText("Configura todas las carpetas pendientes con un clic. Conserva los archivos anteriores. Cierra navegadores y aplicaciones que usen estas carpetas antes de cambiar rutas.");
        try{_=PreferredPaths.Target();}catch(Exception ex){AddText("Primero configura la unidad preferida: "+ex.Message);return;}
        var summary=new System.Windows.Controls.TextBlock{TextWrapping=System.Windows.TextWrapping.Wrap,Margin=new System.Windows.Thickness(0,8,0,8)};
        var grid=MakeGrid(Array.Empty<DownloadService.RouteResult>(),[("Carpeta","Folder"),("Ruta","Path"),("Estado","State")]);
        void ShowRoutes()
        {
            var rows=DownloadService.Routes.Select(r=>{
                try{var path=DownloadService.Current(r.Name);var same=string.Equals(path,DownloadService.Destination(r.Name),StringComparison.OrdinalIgnoreCase);return new DownloadService.RouteResult(r.Label,path,same?"Ruta configurada; falta prueba":"Pendiente",false);}
                catch(Exception ex){return new DownloadService.RouteResult(r.Label,"",ex.Message,false);}
            }).ToArray();
            grid.ItemsSource=rows;summary.Text="Revisa las seis rutas y ejecuta la prueba.";
        }
        async Task Execute(bool redirect)
        {
            if(redirect&&System.Windows.MessageBox.Show(this,"¿Redirigir todas las carpetas pendientes y comprobar las seis? No se trasladan ni eliminan archivos anteriores.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic(redirect?"Configurando carpetas...":"Verificando carpetas...",async token=>{
                folderRoutesVerified=false;
                var progress=new Progress<(int Done,int Total,string Stage)>(p=>{if(!token.IsCancellationRequested)ReportProgress(p.Done,p.Total,p.Stage);});
                var rows=await Task.Run(()=>DownloadService.ProcessAll(redirect,token,progress),token);
                grid.ItemsSource=rows;folderRoutesVerified=rows.Length==6&&rows.All(r=>r.Verified);
                summary.Text=$"{rows.Count(r=>r.Verified)}/6 carpetas verificadas mediante escritura y lectura. "+(folderRoutesVerified?"Puedes continuar.":"Revisa las incidencias.");
            });
        }
        AddAsyncButton("Redirigir todas las carpetas pendientes",()=>Execute(true));
        AddAsyncButton("Verificar funcionamiento de todas las carpetas",()=>Execute(false));
        content.Children.Add(summary);content.Children.Add(grid);ShowRoutes();
        AddButton("Continuar al siguiente paso",()=>menu.SelectedIndex=0);
        AddText("Archivos anteriores: se conservan. Revisa y copia los que necesites; no se eliminan automáticamente.",17,true);
        foreach(var route in DownloadService.Routes)
        {
            var legacy=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),route.Name);
            if(System.IO.Directory.Exists(legacy))AddButton("Revisar archivos anteriores de "+route.Label,()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=true,Arguments=string.Concat((char)34,legacy,(char)34)}));
        }
        AddText("Prueba adicional: descarga un archivo desde tu navegador y confirma su destino. Las aplicaciones pueden usar rutas propias.");
    }
    private void CacheView()
    {
        AddAsyncButton("Configurar todas las cachés compatibles pendientes",async()=>{
            if(System.Windows.MessageBox.Show(this,"¿Configurar npm y pip en la unidad preferida? No se borran cachés anteriores.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic("Configurando cachés...",async token=>{
                var progress=new Progress<(int Done,int Total,string Stage)>(p=>{if(!token.IsCancellationRequested)ReportProgress(p.Done,p.Total,p.Stage);});
                var results=await Task.Run(()=>CacheService.ConfigureAll(token,progress),token);
                AddText(string.Join("\n",results));
            });
        });
        var cacheGrid=MakeGrid(Array.Empty<CacheSample>(),[("Aplicación","Application"),("Ruta","Path"),("MB lógicos","MB"),("Archivos","Files"),("Parcial","Partial")]);content.Children.Add(cacheGrid);
        AddAsyncButton("Medir cachés conocidas (solo lectura)",async()=>await RunDiagnostic("Midiendo cachés...",async token=>cacheGrid.ItemsSource=await Task.Run(()=>CacheInventory.Read(token),token)));
        AddText("La medición cubre rutas conocidas, no todas las aplicaciones ni perfiles. No borra ni mueve datos.");
        AddText("Configura únicamente variables de entorno de usuario documentadas para npm y pip. Los datos antiguos no se eliminan ni se trasladan.");
        foreach(var tool in new[]{"npm","pip"})
        {
            var name=tool;
            AddText(name+" · "+CacheService.Variable(name),19,true);
            AddText("Valor de usuario: "+(CacheService.Current(name)??"No configurado"));
            AddMutationButton("Configurar caché "+name,()=>{
                var dest=CacheService.Destination(name);
                if(System.Windows.MessageBox.Show(this,$"¿Configurar {CacheService.Variable(name)} en {dest}? Se conserva la caché anterior.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                CacheService.Configure(name,dest);Render();status.Text="Variable verificada; reinicia la terminal y comprueba la herramienta.";
            });
        }
        AddText("Verificación manual: npm config get cache / pip cache dir. Una configuración de proyecto o de proceso puede prevalecer.");
        AddText("Brave, VS Code, OBS, EA App, NVIDIA, Telegram, WhatsApp y Windows Update: gestión específica pendiente. No se mueve AppData ni se borra una caché desconocida.");
    }
}
