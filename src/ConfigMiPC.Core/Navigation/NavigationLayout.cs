namespace ConfigMiPC.Core;

internal sealed record NavigationRoute(string Label, int Module, string Section = "");
internal sealed record NavigationArea(string Label, NavigationRoute[] Routes);
internal static class NavigationLayout
{
    internal static readonly NavigationArea[] Areas = [
        new("Inicio",[new("Resumen",1),new("Detalles del computador",1,"monitor"),new("Diagnóstico",15),new("Optimización inteligente",15,"limits"),new("Recomendaciones",5,"alerts"),new("Inicio de Windows",5,"startup"),new("Mediciones comparables",5,"performance"),new("Hardware",2),new("Controladores",18),new("Herramientas de inicio",17),new("Consultas de Windows",15,"queries"),new("Estado y configuración inicial",1,"details")]),
        new("Espacio",[new("Liberar espacio",4,"analysis"),new("Detalles del disco C",4,"disk"),new("Limpieza",13),new("Descargas",11),new("Duplicados",14),new("Traslados",7),new("Cachés",12),new("Almacenamiento",4),new("Auditoría",6)]),
        new("Programas",[new("Programas de inicio",10,"start"),new("Ubicación de programas",10),new("Uso, desinstalación y residuos",5,"programs")]),
        new("Juegos",[new("Modo juego",5,"games"),new("Requisitos e historial",5,"gaming"),new("Perfiles de energía",16)]),
        new("Ajustes",[new("Ajustes principales",24,"simple"),new("Qué hizo la app",21,"simple"),new("Preferencias",24),new("Guardian",5),new("Hábitos",5,"habits"),new("Configuración inicial",3),new("Reglas",8),new("Excepciones",9),new("Respaldos",20),new("Recuperación",22),new("Historial",21),new("Actualización de ConfigMiPC",23),new("Herramientas de Windows",19)])
    ];
    internal static NavigationArea AreaFor(int module, string section = "")
        => Areas.FirstOrDefault(a => a.Routes.Any(r => r.Module == module && r.Section == section)) ?? Areas[0];
}
