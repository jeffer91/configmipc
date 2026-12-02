using System.IO;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private bool hardwareReviewed,folderRoutesVerified;
    private sealed record HardwareReview(DateTimeOffset Date,string Machine,int Build);
    private bool HardwareRecent()
    {
        try{var r=LocalDatabase.Default.Read<HardwareReview>("hardware-review");return r is not null&&r.Machine==Environment.MachineName&&r.Build==Environment.OSVersion.Version.Build&&r.Date>DateTimeOffset.Now.AddDays(-7)&&r.Date<=DateTimeOffset.Now;}catch{return false;}
    }
    private bool FolderReportCurrent()
    {
        try
        {
            var target=PreferredPaths.Target();var file=Path.Combine(LocalDatabase.DataFolder,"folder-verification.json");
            if(!File.Exists(file)||new FileInfo(file).Length>65536)return false;
            using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));var d=doc.RootElement;
            var date=d.GetProperty("Date").GetDateTimeOffset();if(date<DateTimeOffset.Now.AddDays(-7)||date>DateTimeOffset.Now)return false;
            if(!string.Equals(d.GetProperty("Volume").GetString(),MigrationNative.VolumeId(target.Root),StringComparison.OrdinalIgnoreCase))return false;
            var rows=d.GetProperty("Results").EnumerateArray().ToArray();
            return rows.Length==6&&DownloadService.Routes.All(r=>rows.Any(x=>x.GetProperty("Folder").GetString()==r.Label&&x.GetProperty("Verified").GetBoolean()&&string.Equals(x.GetProperty("Path").GetString(),DownloadService.Current(r.Name),StringComparison.OrdinalIgnoreCase)&&string.Equals(DownloadService.Current(r.Name),DownloadService.Destination(r.Name),StringComparison.OrdinalIgnoreCase)));
        }catch{return false;}
    }
    private void GuidedSteps(IReadOnlyList<VolumeInfo> volumes)
    {
        AddText("Resumen de configuración",22,true);
        hardwareReviewed=HardwareRecent();folderRoutesVerified=FolderReportCurrent();
        var system=volumes.FirstOrDefault(v=>v.IsSystem);
        var candidate=volumes.Any(v=>v.Eligible&&v.Format=="NTFS");
        VolumeInfo? target=null;
        try{target=PreferredPaths.Target();}catch{}
        bool structure=false,routes=false,cache=false,guardian=false;
        int detected=0;int programCount=ProgramService.Catalog.Count(x=>x.Id is not null);
        try{var results=LocalDatabase.Default.Read<Dictionary<string,string>>("program-results");if(results is not null)detected=ProgramService.Catalog.Count(x=>x.Id is not null&&(results.TryGetValue(PackageCenter.Key(x.Source,x.Id),out var value)||results.TryGetValue(x.Id,out value))&&(value.StartsWith("Instalado")||value.StartsWith("Actualizado")||value.StartsWith("Actualización disponible")));}catch{}
        if(target is not null)
        {
            try{structure=SetupService.Folders.All(n=>{try{PreferredPaths.CheckDirectory(Path.Combine(target.Root,n));return true;}catch{return false;}});}catch{}
            try{routes=DownloadService.Routes.All(r=>string.Equals(DownloadService.Current(r.Name),DownloadService.Destination(r.Name),StringComparison.OrdinalIgnoreCase));}catch{}
            try{cache=new[]{"npm","pip"}.All(n=>string.Equals(CacheService.Current(n),CacheService.Destination(n),StringComparison.OrdinalIgnoreCase));}catch{}
        }
        try{var s=GuardianStore.Settings();guardian=s.Enabled&&!s.Paused&&GuardianStore.State().IsRecent;}catch{}
        var steps=new (string Label,string State,int Module,bool Done)[]{
            ("Espacio de Windows",system is null?"No disponible":system.TotalBytes>0&&system.FreeBytes>=10L*1073741824&&100d*system.FreeBytes/system.TotalBytes>=25?"Óptimo (25 % libre o más)":"Revisar espacio",4,system is not null&&system.TotalBytes>0&&system.FreeBytes>=10L*1073741824&&100d*system.FreeBytes/system.TotalBytes>=25),
            ("Unidad secundaria",target is not null?"Unidad preferida verificada":candidate?"Selecciona y guarda la unidad":"Prepara el segundo disco en Windows",3,target is not null),
            ("Estructura de carpetas",structure?"Carpetas verificadas":"Crear o revisar carpetas",3,structure),
            ("Hardware",hardwareReviewed?"Consulta reciente registrada":"Consultar componentes",2,hardwareReviewed),
            ("Carpetas personales",routes&&folderRoutesVerified?"Seis carpetas verificadas":routes?"Verificar escritura y lectura":"Redirigir carpetas pendientes",11,routes&&folderRoutesVerified),
            ("Caché de desarrollo",cache?"Variables configuradas; uso por herramientas por verificar":"Configurar si usas npm y pip",12,cache),
            ("Programas",$"{detected}/{programCount} detectados en última consulta; revisar vigencia y ubicación",10,false),
            ("Guardian",guardian?"Actividad reciente":"Activación opcional tras revisar el equipo",5,guardian)
        };
        var completed=steps.Count(s=>s.Done);
        AddText($"{completed}/{steps.Length} comprobaciones actuales · {steps.Length-completed} pendientes o por revisar",16,true);
        var compact=new System.Windows.Controls.StackPanel();
        foreach(var step in steps)
        {
            var row=new System.Windows.Controls.DockPanel{Margin=new System.Windows.Thickness(0,2,0,2)};
            var label=new System.Windows.Controls.TextBlock{Text=step.Label,Width=195};
            System.Windows.Controls.DockPanel.SetDock(label,System.Windows.Controls.Dock.Left);row.Children.Add(label);
            row.Children.Add(new System.Windows.Controls.TextBlock{Text=(step.Done?"✓ ":"○ ")+step.State,Foreground=Brush(step.Done?"#16754B":"#986000"),TextWrapping=System.Windows.TextWrapping.Wrap});
            compact.Children.Add(row);
        }
        content.Children.Add(compact);
        AddText("Siguiente paso",19,true);
        var next=steps.FirstOrDefault(s=>!s.Done);
        if(next.Label is not null){AddText(next.Label+" · "+next.State,17,true);AddButton("Continuar: "+next.Label,()=>menu.SelectedIndex=next.Module-1);}
        else AddText("Las comprobaciones automáticas anteriores no requieren cambios. Revisa programas y rendimiento.");

        AddButton("Consultar hardware",()=>menu.SelectedIndex=1);
        AddButton("Revisar programas",()=>menu.SelectedIndex=9);
        AddButton("Revisar controladores",()=>menu.SelectedIndex=17);
        AddButton("Medir rendimiento",()=>menu.SelectedIndex=14);
        AddText("El asistente no modifica automáticamente el sistema. Las comprobaciones no sustituyen pruebas de instalación o salud.");
    }
}
