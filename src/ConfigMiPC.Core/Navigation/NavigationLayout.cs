namespace ConfigMiPC.Core;

internal sealed record NavigationRoute(string Label, int Module, string Section = "");
internal sealed record NavigationArea(string Label, NavigationRoute[] Routes);
internal static class NavigationLayout
{
    internal static readonly NavigationArea[] Areas = [
        new("Inicio",[new("Resumen",1),new("Detalles y configuración inicial",1,"details"),new("Recomendaciones",5,"alerts")]),
        new("Disco C",[new("Análisis de disco C: qué mover y optimizar",4,"analysis")]),
        new("Programas",[new("Ubicación de programas",10),new("Uso, desinstalación y residuos",5,"programs")]),
        new("Archivos",[new("Almacenamiento",4),new("Auditoría",6),new("Traslados",7),new("Descargas",11),new("Limpieza",13),new("Duplicados",14),new("Cachés",12)]),
        new("Rendimiento",[new("Diagnóstico",15),new("Optimización inteligente",15,"limits"),new("Consultas de Windows",15,"queries"),new("Mediciones comparables",5,"performance"),new("Inicio de Windows",5,"startup"),new("Hardware",2),new("Controladores",18),new("Herramientas de inicio",17)]),
        new("Gaming",[new("Sesión y requisitos",5,"gaming"),new("Perfiles de energía",16)]),
        new("Ajustes",[new("Preferencias",24),new("Guardian",5),new("Hábitos",5,"habits"),new("Configuración inicial",3),new("Reglas",8),new("Excepciones",9),new("Respaldos",20),new("Recuperación",22),new("Historial",21),new("Actualización de ConfigMiPC",23),new("Herramientas de Windows",19)])
    ];
    internal static NavigationArea AreaFor(int module, string section = "")
        => Areas.FirstOrDefault(a => a.Routes.Any(r => r.Module == module && r.Section == section)) ?? Areas[0];
}
