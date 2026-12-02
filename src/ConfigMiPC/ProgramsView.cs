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
        var grid=MakeGrid(ProgramService.Catalog,[("Programa","Name"),("ID","Id"),("Método","Method")]);content.Children.Add(grid);
        AddButton("Abrir sitio oficial del programa seleccionado",()=>{if(grid.SelectedItem is ProgramEntry entry)ProgramService.OpenOfficial(entry);});
        var input=RuleInput("Nombre a buscar o ID exacto");
        AddButton("Usar ID del catálogo",()=>{if(grid.SelectedItem is ProgramEntry e&&e.Id is not null)input.Text=e.Id;});
        var output=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,MaxHeight=300,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        AddButton("Buscar en WinGet",async()=>await RunDiagnostic("Buscando paquetes...",async t=>output.Text=await ProgramService.Query(input.Text,false,t)));
        AddButton("Consultar ficha del ID exacto",async()=>await RunDiagnostic("Consultando paquete...",async t=>output.Text=await ProgramService.Query(input.Text,true,t)));
        content.Children.Add(output);
        var install=new Button{Content="Autorizar instalación interactiva del ID",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,10,0,10),Padding=new Thickness(12)};
        install.Click+=async(_,_)=>{
            if(externalOperation){status.Text="Ya hay una operación de programas.";return;}
            try{
                if(externalOperation)throw new InvalidOperationException("Ya hay una operación de programas.");
                var id=ProgramService.ValidateId(input.Text);var folder=ProgramService.ProposedFolder(id);
                if(System.Windows.MessageBox.Show(this,$"¿Solicitar instalación de {id} desde WinGet en {folder}? Comprueba primero la ficha. El instalador puede ignorar la ruta o requerir permisos. No se aceptarán acuerdos automáticamente.","Instalar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                using var lease=ConfigMiPC.Core.OperationGate.Enter();externalOperation=true;
                install.IsEnabled=false;status.Text="Instalador en ejecución. Para cancelar usa su propia ventana.";
                output.Text=await ProgramService.Install(id,folder);status.Text="Instalador finalizado. Revisa el resultado y la ubicación.";
            }catch(Exception ex){status.Text="Instalación no completada: "+ex.Message;}finally{externalOperation=false;install.IsEnabled=true;}
        };
        content.Children.Add(install);
        AddButton("Consultar inventario registrado",async()=>await RunDiagnostic("Leyendo inventario...",async t=>{
            var list=await Task.Run(()=>GuardianInventory.Read(t),t);
            output.Text=string.Join(Environment.NewLine,list.Select(a=>$"{a.Name} {a.Version} | {a.Location}"));
        }));
        AddText("Administración de programas instalados",19,true);
        AddButton("Listar paquetes instalados (WinGet)",async()=>await RunDiagnostic("Consultando...",async t=>output.Text=await ProgramService.ListInstalled(false,t)));
        AddButton("Buscar actualizaciones disponibles",async()=>await RunDiagnostic("Consultando...",async t=>output.Text=await ProgramService.ListInstalled(true,t)));
        AddButton("Comprobar ID instalado",async()=>await RunDiagnostic("Consultando ID...",async t=>output.Text=await ProgramService.ListExact(input.Text,t)));
        foreach(var pair in new[]{("upgrade","Actualizar"),("repair","Reparar"),("uninstall","Desinstalar")})
        {
            var op=pair.Item1;var label=pair.Item2;
            var button=new Button{Content=label+" ID exacto",Margin=new Thickness(0,5,0,5),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(10)};
            button.Click+=async(_,_)=>{
                if(externalOperation){status.Text="Ya hay una operación de programas.";return;}
                try
                {
                    if(externalOperation)throw new InvalidOperationException("Ya hay una operación de programas.");
                    var id=ProgramService.ValidateId(input.Text);
                    if(System.Windows.MessageBox.Show(this,$"¿{label} {id} mediante WinGet? Comprueba primero el ID instalado. El proveedor puede modificar o retirar datos de la aplicación. Guarda tus datos antes de continuar.","Autorizar operación",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    using var lease=ConfigMiPC.Core.OperationGate.Enter();externalOperation=true;
                    button.IsEnabled=false;status.Text="Operación interactiva en curso.";
                    output.Text=await ProgramService.Maintain(op,id);
                    status.Text="Operación finalizada: revisa el código y comprobación posterior.";
                }
                catch(Exception ex){status.Text="No completado: "+ex.Message;}
                finally{externalOperation=false;button.IsEnabled=true;}
            };
            content.Children.Add(button);
        }
        AddText("No se fuerzan cambios, no se ejecuta desinstalación masiva ni se eliminan carpetas manualmente. La reparación depende de WinGet y del instalador.");
        AddText("Word y Excel web no requieren comprar Office. FC 26 y PokeMMO requieren instalación guiada; selecciona su biblioteca de juegos en la unidad secundaria. No se trasladan programas instalados por fuerza.");
    }
    private void DownloadsView()
    {
        AddText("Redirección oficial de seis carpetas de Windows. Solo se cambian ubicaciones convencionales vacías; no se mueven ni eliminan datos.");
        foreach(var route in DownloadService.Routes)
        {
            try
            {
                var old=DownloadService.Current(route.Name);
                AddText(route.Label+": "+old,17,true);
                AddMutationButton("Configurar "+route.Label+" en unidad preferida",()=>{
                    var next=DownloadService.Destination(route.Name);
                    if(System.Windows.MessageBox.Show(this,$"¿Cambiar {route.Label} de {old} a {next}? Ambas carpetas deben estar vacías. No se moverán archivos.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    DownloadService.RedirectEmpty(old,next,route.Name);Render();status.Text="Ubicación verificada. Reinicia las aplicaciones abiertas.";
                });
            }
            catch(Exception ex){AddText(route.Label+": no disponible. "+ex.Message);}
        }
        AddMutationButton("Configurar todas las carpetas vacías",()=>{
            var target=ConfigMiPC.Core.PreferredPaths.Target();
            if(System.Windows.MessageBox.Show(this,$"¿Redirigir las seis carpetas personales a {target.Root}? Solo se cambiarán carpetas convencionales vacías. Las demás se omiten sin borrar nada.","Confirmar",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var results=new List<string>();
            foreach(var route in DownloadService.Routes)
            {
                try{DownloadService.RedirectEmpty(DownloadService.Current(route.Name),DownloadService.Destination(route.Name),route.Name);results.Add(route.Label+": verificada");}
                catch(Exception ex){results.Add(route.Label+": omitida / revisar — "+ex.Message);}
            }
            Render();AddText(string.Join(Environment.NewLine,results));status.Text="Revisa el resultado individual.";
        });
        AddText("Configuración guiada por aplicación",19,true);
        foreach(var text in new[]{"Brave: Configuración > Descargas; elegir Descargas de la unidad secundaria. ChatGPT/Claude web dependen de esa configuración.","Telegram y WhatsApp: revisar opciones de descarga y guardado de archivos.","GitHub Desktop: elegir carpeta Proyectos al clonar repositorios.","VS Code: abrir proyectos guardados en la unidad secundaria.","OBS: Ajustes > Salida > Ruta de grabación; elegir Videos/OBS.","EA App/Steam/PokeMMO: elegir biblioteca de Juegos mediante las opciones oficiales."})AddText(text);
        AddText("Las rutas particulares de las aplicaciones no se modifican ni se verifican automáticamente en esta entrega.");
    }
    private void CacheView()
    {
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
