using System.IO;
using System.Windows;
using System.Windows.Controls;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private sealed record InstallRow(ProgramEntry Entry,CheckBox Pick,TextBlock State);
    private void AddProgramInstaller()
    {
        var rows=new List<InstallRow>();
        var list=new StackPanel();
        var summary=new TextBlock{Margin=new Thickness(0,6,0,8),TextWrapping=TextWrapping.Wrap};
        var order=new[]{"Brave.Brave","7zip.7zip","Git.Git","Microsoft.VisualStudioCode","GitHub.GitHubDesktop","OpenJS.NodeJS.LTS","Python.Python.3.13","Gyan.FFmpeg","Foxit.FoxitReader","OBSProject.OBSStudio","Telegram.TelegramDesktop","ElectronicArts.EADesktop"};
        var packages=ProgramService.Catalog.Where(x=>x.Id is not null).OrderBy(x=>{var i=Array.IndexOf(order,x.Id);return i<0?999:i;}).ToList();
        try{foreach(var id in LocalDatabase.Default.Read<string[]>("extra-programs")??[])if(!packages.Any(x=>x.Id==id))packages.Add(new(id,ProgramService.ValidateId(id),"https://github.com/microsoft/winget-pkgs","WinGet"));}catch{}
        var states=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try{states=LocalDatabase.Default.Read<Dictionary<string,string>>("program-results")??states;}catch{}
        void Refresh()=>summary.Text=$"{rows.Count(r=>r.Pick.IsChecked==true)} seleccionados / {rows.Count} instalables · {rows.Count(r=>r.State.Text.StartsWith("Instalado"))} detectados · {rows.Count(r=>r.State.Text.StartsWith("Error"))} con incidencias";
        void AddRow(ProgramEntry item)
        {
            var pick=new CheckBox{Content=item.Name,MinWidth=210,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,12,3)};
            var state=new TextBlock{Text=states.TryGetValue(item.Id!,out var value)?"Anterior: "+value:"Sin comprobar",TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            var row=new DockPanel();DockPanel.SetDock(pick,Dock.Left);row.Children.Add(pick);row.Children.Add(state);list.Children.Add(row);
            rows.Add(new(item,pick,state));pick.Checked+=(_,_)=>Refresh();pick.Unchecked+=(_,_)=>Refresh();Refresh();
        }
        foreach(var item in packages)AddRow(item);
        void SetState(InstallRow r,string value){r.State.Text=value;states[r.Entry.Id!]=value;LocalDatabase.Default.Write("program-results",states);Refresh();}
        void Select(Func<InstallRow,bool> predicate){foreach(var row in rows)row.Pick.IsChecked=predicate(row);}
        async Task Verify(bool selectMissing)
        {
            await RunDiagnostic("Verificando programas...",async token=>{
                if(selectMissing)Select(_=>false);
                int done=0;
                foreach(var row in rows)
                {
                    token.ThrowIfCancellationRequested();ReportProgress(done,rows.Count,row.Entry.Name);
                    ProgramService.Presence presence;
                    try{presence=await ProgramService.Detect(row.Entry.Id!,token);}
                    catch(OperationCanceledException){throw;}
                    catch(Exception ex){SetState(row,"Error de consulta: "+ex.Message);break;}
                    SetState(row,presence switch{ProgramService.Presence.Installed=>"Instalado (ubicación por revisar)",ProgramService.Presence.Missing=>"Pendiente",_=>"No confirmado: revisar WinGet"});
                    if(selectMissing)row.Pick.IsChecked=presence==ProgramService.Presence.Missing;
                    ReportProgress(++done,rows.Count,row.Entry.Name);
                }
            });
        }
        async Task InstallRows(InstallRow[] chosen)
        {
            if(chosen.Length==0){status.Text="Selecciona al menos un programa.";return;}
            var plans=chosen.Select(r=>(Row:r,Folder:ProgramService.ProposedFolder(r.Entry.Id!))).ToArray();
            if(System.Windows.MessageBox.Show(this,"¿Instalar los paquetes seleccionados, uno por uno? Se omiten los ya detectados. Los instaladores pueden pedir permisos, acuerdos y usar C. No se aceptan acuerdos automáticamente.\n"+string.Join("\n",plans.Select(p=>p.Row.Entry.Name)),"Confirmar cola",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunDiagnostic("Instalando programas...",async token=>{
                int done=0;
                foreach(var plan in plans)
                {
                    token.ThrowIfCancellationRequested();var r=plan.Row;ReportProgress(done,plans.Length,r.Entry.Name);
                    ProgramService.Presence before;
                    try{before=await ProgramService.Detect(r.Entry.Id!,token);}
                    catch(OperationCanceledException){throw;}
                    catch(Exception ex){SetState(r,"Error de consulta: "+ex.Message);break;}
                    if(before==ProgramService.Presence.Installed){SetState(r,"Instalado (omitido; ubicación por revisar)");}
                    else if(before==ProgramService.Presence.Unknown){SetState(r,"No confirmado: instalación omitida");}
                    else
                    {
                        SetState(r,"Instalando...");
                        try
                        {
                            var result=await ProgramService.Install(r.Entry.Id!,plan.Folder);
                            var presence=await ProgramService.Detect(r.Entry.Id!,token);
                            SetState(r,presence==ProgramService.Presence.Installed?(result.Contains("Ruta declarada coincidente:")?"Instalado · ruta declarada coincidente":"Instalado · ubicación por revisar"):"Revisar: instalación no confirmada");
                            LocalHistory.Add("Programas",r.Entry.Id!,result);
                        }
                        catch(OperationCanceledException){throw;}
                        catch(Exception ex){SetState(r,"Error: "+ex.Message);break;}
                    }
                    ReportProgress(++done,plans.Length,r.Entry.Name);
                }
            });
        }
        AddButton("Seleccionar todo",()=>Select(_=>true));
        AddButton("Deseleccionar todo",()=>Select(_=>false));
        AddAsyncButton("Seleccionar solo pendientes",()=>Verify(true));
        AddAsyncButton("Verificar instalaciones",()=>Verify(false));
        content.Children.Add(summary);content.Children.Add(list);
        AddAsyncButton("Instalar seleccionados",()=>InstallRows(rows.Where(r=>r.Pick.IsChecked==true).ToArray()));
        AddAsyncButton("Instalar todos los compatibles",()=>InstallRows(rows.ToArray()));
        AddAsyncButton("Reintentar fallidos",()=>InstallRows(rows.Where(r=>states.TryGetValue(r.Entry.Id!,out var s)&&(s.StartsWith("Error")||s.StartsWith("Revisar"))).ToArray()));
        AddButton("Cancelar cola después del instalador actual",()=>diagnostic?.Cancel());
        var extra=RuleInput("Añadir otro programa: ID exacto WinGet (consulta la ficha primero)");
        AddAsyncButton("Comprobar y agregar ID",async()=>{
            var id=ProgramService.ValidateId(extra.Text.Trim());
            if(rows.Any(r=>string.Equals(r.Entry.Id,id,StringComparison.OrdinalIgnoreCase)))return;
            await RunDiagnostic("Consultando nuevo paquete...",async token=>{
                var details=await ProgramService.Query(id,true,token);
                if(!details.StartsWith("Código: 0\n",StringComparison.Ordinal))throw new IOException("No se encontró un paquete válido.");
                if(System.Windows.MessageBox.Show(this,details+"\n¿Agregar este paquete al catálogo local?","Revisar editor y paquete",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var ids=(LocalDatabase.Default.Read<string[]>("extra-programs")??[]).Append(id).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToArray();
                LocalDatabase.Default.Write("extra-programs",ids);AddRow(new(id,id,"https://github.com/microsoft/winget-pkgs","WinGet"));
            });
        });
        AddText("Servicios web y juegos guiados",17,true);
        foreach(var entry in ProgramService.Catalog.Where(x=>x.Id is null))AddButton("Abrir "+entry.Name+" · "+entry.Method,()=>ProgramService.OpenOfficial(entry));
        AddText("La cola se detiene ante un error de instalación o consulta. Los elementos no confirmados se omiten. Los juegos requieren licencia o sesión; los servicios web no se instalan como programas.");
    }
}
