using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private CancellationTokenSource? diagnostic;
    private void CancelDiagnostic() { diagnostic?.Cancel(); }
    private async Task RunDiagnostic(string label, Func<CancellationToken,Task> operation)
    {
        if (diagnostic is not null) { status.Text = "Hay una consulta en ejecución o cancelándose. Espera a que finalice antes de iniciar otra."; return; }
        IDisposable? acquired;
        try{acquired=OperationGate.TryEnter();}catch(Exception ex){status.Text="No se pudo coordinar la operación: "+ex.Message;return;}
        using var lease=acquired;
        if(lease is null){status.Text="Otra operación o Guardian está trabajando. Reintenta cuando termine.";return;}
        using var source = new CancellationTokenSource();
        diagnostic = source; status.Text = label;StartProgress(label);
        try { await operation(source.Token); if (!source.IsCancellationRequested && diagnostic == source) status.Text = "Consulta completada."; }
        catch (OperationCanceledException) { if (diagnostic == source) status.Text = "Consulta cancelada."; }
        catch (Exception ex) { if (diagnostic == source) status.Text = "Consulta no completada: "+ex.Message; }
        finally { if (diagnostic == source) diagnostic = null; FinishProgress(); }
    }
    private void Hardware()
    {
        AddText("Diagnóstico rápido mediante funciones nativas de Windows, sin PowerShell ni WMI. El diagnóstico detallado es opcional y se interrumpe si los proveedores no responden.");
        var output = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 150, MaxHeight = 500, Margin = new Thickness(0,12,0,0) };
        AddAsyncButton("Consultar hardware (rápido)",async () => await RunDiagnostic("Consultando hardware nativo...", async token =>
        {
            var progress=new Progress<HardwareService.ProgressInfo>(p=>{
                if(!token.IsCancellationRequested){output.Text=p.Output;ReportProgress(p.Completed,p.Total,p.Stage);}
            });
            output.Text = await Task.Run(()=>NativeHardware.Read(token,progress),token);
            hardwareReviewed=true;
            LocalDatabase.Default.Write("hardware-review",new HardwareReview(DateTimeOffset.Now,Environment.MachineName,Environment.OSVersion.Version.Build));
        }));
        AddAsyncButton("Consultar detalles adicionales (opcional)",async()=>await RunDiagnostic("Consultando proveedores de Windows...",async token=>{
            var progress=new Progress<HardwareService.ProgressInfo>(p=>{
                if(!token.IsCancellationRequested){output.Text=p.Output;ReportProgress(p.Completed,p.Total,p.Stage);}
            });
            output.Text=await HardwareService.ReadAsync(token,progress);
        }));
        AddButton("Abrir información del sistema de Windows",()=>WindowsQuery.Open("ms-settings:about"));
        AddButton("Abrir activación de Windows",()=>WindowsQuery.Open("ms-settings:activation"));
        AddButton("Cancelar consulta", () => diagnostic?.Cancel());
        content.Children.Add(output);
    }
    private void AddStorageHistory()
    {
        AddText("Historial local de espacio libre",19,true);
        AddText("Capturas manuales: se guardan hasta 90 días y 2.000 registros. No se calcula una predicción con datos insuficientes.");
        AddButton("Guardar captura actual", () => { StorageHistory.Capture(); Render(); status.Text = "Captura local guardada."; });
        var all = StorageHistory.Load();
        var system = VolumeService.Read().FirstOrDefault(v=>v.IsSystem);
        if (system?.Serial is null) { AddText("Identidad del volumen del sistema no disponible."); return; }
        var samples = all.Where(x=>x.Serial==system.Serial && string.Equals(x.Root,system.Root,StringComparison.OrdinalIgnoreCase) && x.TotalBytes==system.TotalBytes).OrderByDescending(x=>x.Date).ToArray();
        if (samples.Length < 2) AddText("Se necesitan al menos dos capturas comparables para medir cambios.");
        else
        {
            var delta = samples[0].FreeBytes - samples[1].FreeBytes;
            AddText($"Cambio entre las dos últimas capturas: {delta / 1073741824d:+0.00;-0.00;0.00} GB libres.");
        }
        AddGrid(samples.Take(30),[("Fecha","Date"),("Unidad","Root"),("Espacio libre (GB)","FreeGB")]);
    }
    private void Audit()
    {
        AddText("Analiza únicamente carpetas personales conocidas del disco del sistema, incluidas ubicaciones antiguas tras redirección. No recorre todo el disco.");
        AddText("Omite enlaces, carpetas protegidas, sincronización reconocible y atributos de riesgo. No comprueba archivos abiertos, enlaces físicos ni dependencias; los tamaños son lógicos, no espacio recuperable garantizado.");
        var resultPanel = new StackPanel();
        AddAsyncButton("Iniciar auditoría de solo lectura",async () => await RunDiagnostic("Analizando carpetas personales...", async token =>
        {
            resultPanel.Children.Clear();
            var progress = new Progress<string>(msg=> { if (!token.IsCancellationRequested) status.Text = msg; });
            var result = await Task.Run(()=>AuditService.Scan(token,progress),token);
            token.ThrowIfCancellationRequested();
            ShowAudit(resultPanel,result);
        }));
        AddButton("Cancelar auditoría", () => diagnostic?.Cancel());
        content.Children.Add(resultPanel);
    }
    private static void ShowAudit(StackPanel panel,AuditResult result)
    {
        void Line(string text,int size=14) => panel.Children.Add(new TextBlock { Text=text, FontSize=size, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,8,0,8) });
        Line(result.Limited ? "Auditoría parcial" : "Auditoría del alcance seleccionado",20);
        Line($"{result.Files:N0} archivos · {result.Bytes/1073741824d:N2} GB lógicos · {result.Skipped:N0} elementos omitidos");
        Line("Ubicaciones: "+(result.Roots.Length==0?"Ninguna":string.Join(Environment.NewLine,result.Roots)));
        Line("Categorías",17);
        panel.Children.Add(MakeGrid(result.Categories,[("Categoría","Category"),("Archivos","Count"),("Tamaño (GB)","SizeGB")]));
        Line("Hasta 200 archivos de mayor tamaño",17);
        panel.Children.Add(MakeGrid(result.Largest,[("Ruta","Path"),("MB","SizeMB"),("Categoría","Category"),("Evaluación preliminar","Assessment"),("Modificado","Modified")]));
        if (result.Notices.Length>0) Line("Avisos (hasta 100):"+Environment.NewLine+string.Join(Environment.NewLine,result.Notices));
        Line("No se ha movido ni eliminado ningún archivo. Las recomendaciones requieren una verificación posterior.");
    }
    private void AddGrid(System.Collections.IEnumerable items,(string Title,string Path)[] fields) => content.Children.Add(MakeGrid(items,fields));
    private static DataGrid MakeGrid(System.Collections.IEnumerable items,(string Title,string Path)[] fields)
    {
        var grid=new DataGrid { ItemsSource=items, IsReadOnly=true, AutoGenerateColumns=false, CanUserAddRows=false, MaxHeight=350, Margin=new Thickness(0,8,0,12), HeadersVisibility=DataGridHeadersVisibility.Column };
        foreach(var (title,path) in fields) grid.Columns.Add(new DataGridTextColumn { Header=title,Binding=new Binding(path) });
        return grid;
    }
}
