using System.IO;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;
namespace ConfigMiPC;
public sealed partial class MainWindow
{
    private bool hardwareReviewed,folderRoutesVerified;
    private void GuidedSteps(IReadOnlyList<VolumeInfo> volumes)
    {
        AddText("Tu siguiente paso",22,true);
        var system=volumes.FirstOrDefault(v=>v.IsSystem);
        var candidate=volumes.Any(v=>v.Eligible&&v.Format=="NTFS");
        VolumeInfo? target=null;
        try{target=PreferredPaths.Target();}catch{}
        bool structure=false,routes=false,cache=false,guardian=false;
        if(target is not null)
        {
            try{structure=SetupService.Folders.All(n=>{try{PreferredPaths.CheckDirectory(Path.Combine(target.Root,n));return true;}catch{return false;}});}catch{}
            try{routes=DownloadService.Routes.All(r=>string.Equals(DownloadService.Current(r.Name),DownloadService.Destination(r.Name),StringComparison.OrdinalIgnoreCase));}catch{}
            try{cache=new[]{"npm","pip"}.All(n=>string.Equals(CacheService.Current(n),CacheService.Destination(n),StringComparison.OrdinalIgnoreCase));}catch{}
        }
        try{var s=GuardianStore.Settings();guardian=s.Enabled&&!s.Paused&&GuardianStore.State().IsRecent;}catch{}
        var steps=new (string Label,string State,int Module,bool Done)[]{
            ("Espacio de Windows",system is null?"No disponible":system.FreeGB>=40?"Óptimo (40 GB libres o más)":"Revisar espacio",4,system?.FreeGB>=40),
            ("Unidad secundaria",target is not null?"Unidad preferida verificada":candidate?"Selecciona y guarda la unidad":"Prepara el segundo disco en Windows",3,target is not null),
            ("Estructura de carpetas",structure?"Carpetas verificadas":"Crear o revisar carpetas",3,structure),
            ("Hardware",hardwareReviewed?"Consulta realizada en esta sesión":"Consultar componentes",2,hardwareReviewed),
            ("Carpetas personales",routes&&folderRoutesVerified?"Seis carpetas verificadas":routes?"Verificar escritura y lectura":"Redirigir carpetas pendientes",11,routes&&folderRoutesVerified),
            ("Caché de desarrollo",cache?"Variables configuradas; uso por herramientas por verificar":"Configurar si usas npm y pip",12,cache),
            ("Guardian",guardian?"Actividad reciente":"Activación opcional tras revisar el equipo",5,guardian)
        };
        var next=steps.FirstOrDefault(s=>!s.Done);
        if(next.Label is not null){AddText(next.Label+" · "+next.State,17,true);AddButton("Continuar: "+next.Label,()=>menu.SelectedIndex=next.Module-1);}
        else AddText("Las comprobaciones automáticas anteriores no requieren cambios. Revisa programas y seguridad.");
        foreach(var step in steps)
        {
            AddText((step.Done?"✓ ":"· ")+step.Label+" — "+step.State);
        }
        AddButton("Consultar hardware",()=>menu.SelectedIndex=1);
        AddButton("Revisar programas",()=>menu.SelectedIndex=9);
        AddButton("Revisar seguridad",()=>menu.SelectedIndex=18);
        AddButton("Revisar controladores",()=>menu.SelectedIndex=17);
        AddButton("Medir rendimiento",()=>menu.SelectedIndex=14);
        AddText("El asistente no modifica automáticamente el sistema. Las comprobaciones no sustituyen pruebas de instalación o salud.");
    }
}
