using System.IO;
using System.Windows;
using System.Windows.Controls;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private void ProgramsView()
    {
        AddText("Catálogo inicial y búsqueda de otros paquetes en WinGet. Revisa el editor, la fuente y los términos de cada instalador.");
        var grid=MakeGrid(ProgramService.Catalog,[("Programa","Name"),("ID","Id"),("Método","Method")]);grid.SelectionMode=DataGridSelectionMode.Extended;content.Children.Add(grid);
        AddButton("Abrir sitio oficial del programa seleccionado",()=>{if(grid.SelectedItem is ProgramEntry entry)ProgramService.OpenOfficial(entry);});
        var input=RuleInput("Nombre a buscar o ID exacto");
        AddButton("Usar ID del catálogo",()=>{if(grid.SelectedItem is ProgramEntry e&&e.Id is not null)input.Text=e.Id;});
        var output=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,MaxHeight=300,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        AddAsyncButton("Buscar en WinGet",async()=>await RunDiagnostic("Buscando paquetes...",async t=>output.Text=await ProgramService.Query(input.Text,false,t)));
        AddAsyncButton("Consultar ficha del ID exacto",async()=>await RunDiagnostic("Consultando paquete...",async t=>output.Text=await ProgramService.Query(input.Text,true,t)));
        content.Children.Add(output);
        var install=new Button{Content="Autorizar instalación interactiva del ID",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,10,0,10),Padding=new Thickness(12)};
        install.Click+=async(_,_)=>{
            bool ownsExternal=false;
            if(externalOperation){status.Text="Ya hay una operación de programas.";return;}
            try{
                if(externalOperation)throw new InvalidOperationException("Ya hay una operación de programas.");
                var id=ProgramService.ValidateId(input.Text);var folder=ProgramService.ProposedFolder(id);
                if(System.Windows.MessageBox.Show(this,$"¿Solicitar instalación de {id} desde WinGet en {folder}? Comprueba primero la ficha. El instalador puede ignorar la ruta o requerir permisos. No se aceptarán acuerdos automáticamente.","Instalar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                using var lease=ConfigMiPC.Core.OperationGate.Enter();externalOperation=true;ownsExternal=true;StartProgress("Instalador externo en ejecución");
                install.IsEnabled=false;status.Text="Instalador en ejecución. Para cancelar usa su propia ventana.";
                output.Text=await ProgramService.Install(id,folder);status.Text="Instalador finalizado. Revisa el resultado y la ubicación.";
            }catch(Exception ex){status.Text="Instalación no completada: "+ex.Message;}finally{if(ownsExternal){externalOperation=false;FinishProgress();}install.IsEnabled=true;}
        };
        content.Children.Add(install);
        AddText("Para una instalación consecutiva, selecciona varios paquetes WinGet en el catálogo con Ctrl o Mayús.");
        AddAsyncButton("Instalar selección consecutivamente",async()=>{
            var selected=grid.SelectedItems.Cast<ProgramEntry>().Where(x=>x.Id is not null).DistinctBy(x=>x.Id).ToArray();
            if(selected.Length==0){status.Text="Selecciona uno o más programas del catálogo con ID WinGet.";return;}
            var plans=selected.Select(x=>(Entry:x,Folder:ProgramService.ProposedFolder(x.Id!))).ToArray();
            if(System.Windows.MessageBox.Show(this,"¿Instalar los siguientes paquetes consecutivamente? Cada instalador puede pedir autorización o ignorar la ruta. Se detendrá la cola ante un error.\n"+string.Join("\n",plans.Select(x=>x.Entry.Name+" · "+x.Folder)),"Confirmar selección",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic("Instalando selección...",async token=>{
                output.Clear();
                int completed=0;
                foreach(var item in plans)
                {
                    token.ThrowIfCancellationRequested();
                    ReportProgress(completed,plans.Length,item.Entry.Name);
                    status.Text="Instalando "+item.Entry.Name+"; usa su propia ventana para cancelar.";
                    var result=await ProgramService.Install(item.Entry.Id!,item.Folder);
                    output.AppendText(item.Entry.Name+": "+result+Environment.NewLine);
                    output.ScrollToEnd();ReportProgress(++completed,plans.Length,item.Entry.Name);
                }
            });
        });
        AddButton("Detener cola después del instalador actual",()=>diagnostic?.Cancel());
        AddAsyncButton("Consultar inventario registrado",async()=>await RunDiagnostic("Leyendo inventario...",async t=>{
            var list=await Task.Run(()=>GuardianInventory.Read(t),t);
            output.Text=string.Join(Environment.NewLine,list.Select(a=>$"{a.Name} {a.Version} | {a.Location}"));
        }));
        AddText("Administración de programas instalados",19,true);
        AddAsyncButton("Listar paquetes instalados (WinGet)",async()=>await RunDiagnostic("Consultando...",async t=>output.Text=await ProgramService.ListInstalled(false,t)));
        AddAsyncButton("Buscar actualizaciones disponibles",async()=>await RunDiagnostic("Consultando...",async t=>output.Text=await ProgramService.ListInstalled(true,t)));
        AddAsyncButton("Comprobar ID instalado",async()=>await RunDiagnostic("Consultando ID...",async t=>output.Text=await ProgramService.ListExact(input.Text,t)));
        foreach(var pair in new[]{("upgrade","Actualizar"),("repair","Reparar"),("uninstall","Desinstalar")})
        {
            var op=pair.Item1;var label=pair.Item2;
            var button=new Button{Content=label+" ID exacto",Margin=new Thickness(0,5,0,5),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(10)};
            button.Click+=async(_,_)=>{
                bool ownsExternal=false;
                if(externalOperation){status.Text="Ya hay una operación de programas.";return;}
                try
                {
                    if(externalOperation)throw new InvalidOperationException("Ya hay una operación de programas.");
                    var id=ProgramService.ValidateId(input.Text);
                    if(System.Windows.MessageBox.Show(this,$"¿{label} {id} mediante WinGet? Comprueba primero el ID instalado. El proveedor puede modificar o retirar datos de la aplicación. Guarda tus datos antes de continuar.","Autorizar operación",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    using var lease=ConfigMiPC.Core.OperationGate.Enter();externalOperation=true;ownsExternal=true;
                    button.IsEnabled=false;status.Text="Operación interactiva en curso.";
                    output.Text=await ProgramService.Maintain(op,id);
                    status.Text="Operación finalizada: revisa el código y comprobación posterior.";
                }
                catch(Exception ex){status.Text="No completado: "+ex.Message;}
                finally{if(ownsExternal){externalOperation=false;FinishProgress();}button.IsEnabled=true;}
            };
            content.Children.Add(button);
        }
        AddText("No se fuerzan cambios, no se ejecuta desinstalación masiva ni se eliminan carpetas manualmente. La reparación depende de WinGet y del instalador.");
        AddText("Word y Excel web no requieren comprar Office. FC 26 y PokeMMO requieren instalación guiada; selecciona su biblioteca de juegos en la unidad secundaria. No se trasladan programas instalados por fuerza.");
    }
    private void DownloadsView()
    {
        AddText("Configura las seis carpetas personales de Windows. Los archivos existentes se conservan exactamente donde están. Las aplicaciones abiertas pueden necesitar reiniciarse.");
        var targetAvailable=false;
        try{_=ConfigMiPC.Core.PreferredPaths.Target();targetAvailable=true;}catch(Exception ex){AddText("Primero configura la unidad preferida: "+ex.Message);}
        foreach(var route in DownloadService.Routes)
        {
            try
            {
                var old=DownloadService.Current(route.Name);
                AddText(route.Label+": "+old,17,true);
                var legacy=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),route.Name);
                if(targetAvailable)
                {
                    var next=DownloadService.Destination(route.Name);
                    if(string.Equals(old,next,StringComparison.OrdinalIgnoreCase))AddText("Correcto: ya usa la unidad preferida.");
                    else
                    {
                        AddText("Destino propuesto: "+next);
                        AddMutationButton("Redirigir "+route.Label+" sin eliminar archivos",()=>{
                            if(System.Windows.MessageBox.Show(this,$"¿Configurar {route.Label} en {next}? Los archivos que ya existen en {old} se quedarán allí; los nuevos archivos podrán guardarse en la nueva ubicación. No se sobrescribe ni elimina nada. Cierra las aplicaciones que usan esa carpeta antes de continuar.","Confirmar redirección",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                            DownloadService.RedirectKeepingFiles(old,next,route.Name);Render();status.Text="Ubicación comprobada. Archivos anteriores conservados.";
                        });
                    }
                }
                if(System.IO.Directory.Exists(legacy))
                {
                    try
                    {
                        int count=System.IO.Directory.EnumerateFileSystemEntries(legacy).Take(101).Count();
                        if(count>0)
                        {
                            AddText("Ubicación anterior: "+legacy+" · "+(count>100?"Más de 100":count.ToString())+" elementos directos (incluidos posibles archivos de configuración). No se han trasladado.");
                            AddButton("Abrir carpeta anterior de "+route.Label,()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){UseShellExecute=true,Arguments="\""+legacy+"\""}));
                        }
                    }catch(Exception ex){AddText("Contenido anterior no comprobado: "+ex.Message);}
                }
            }
            catch(Exception ex){AddText(route.Label+": no disponible. "+ex.Message);}
        }
        if(targetAvailable)AddMutationButton("Configurar todas las rutas pendientes conservando archivos",()=>{
            var target=ConfigMiPC.Core.PreferredPaths.Target();
            if(System.Windows.MessageBox.Show(this,$"¿Redirigir las carpetas convencionales pendientes a {target.Root}? Los archivos existentes permanecen en sus ubicaciones. Se omiten rutas ya configuradas y ubicaciones no compatibles. Cierra las aplicaciones que las utilizan.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var results=new List<string>();
            foreach(var route in DownloadService.Routes)
            {
                try{
                    var old=DownloadService.Current(route.Name);var dest=DownloadService.Destination(route.Name);
                    if(string.Equals(old,dest,StringComparison.OrdinalIgnoreCase)){results.Add(route.Label+": ya configurada");continue;}
                    DownloadService.RedirectKeepingFiles(old,dest,route.Name);
                    results.Add(route.Label+": redirigida; archivos anteriores conservados");
                }catch(Exception ex){results.Add(route.Label+": omitida / revisar — "+ex.Message);}
            }
            Render();AddText(string.Join(Environment.NewLine,results));status.Text="Revisa el resultado individual.";
        });
        AddText("Si necesitas trasladar archivos existentes, abre la carpeta anterior y copia los archivos a la nueva ubicación. Verifica que abran antes de eliminar originales. No se eliminan automáticamente descargas ni accesos de escritorio.");
        AddText("Configuración guiada por aplicación",19,true);
        foreach(var text in new[]{"Brave: Configuración > Descargas; elegir Descargas de la unidad secundaria. ChatGPT/Claude web dependen de esa configuración.","Telegram y WhatsApp: revisar opciones de descarga y guardado de archivos.","GitHub Desktop: elegir carpeta Proyectos al clonar repositorios.","VS Code: abrir proyectos guardados en la unidad secundaria.","OBS: Ajustes > Salida > Ruta de grabación; elegir Videos/OBS.","EA App/Steam/PokeMMO: elegir biblioteca de Juegos mediante las opciones oficiales."})AddText(text);
        AddText("Las rutas particulares de las aplicaciones no se modifican ni se verifican automáticamente en esta entrega.");
    }
    private void CacheView()
    {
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
