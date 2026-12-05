using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record DestinationGuide(string Id, string Name, string Relative, string Method, string Instructions, string Verify,
    string Source, string Tool = "")
{
    public string Mode => Tool.Length == 0 ? "Guiado" : "Configurable por ConfigMiPC";
}
internal sealed record DestinationRow(DestinationGuide Guide, string Path, string State, string Observation)
{
    public string Name => Guide.Name;
    public string Mode => Guide.Mode;
}
internal static class ApplicationDestinations
{
    internal static readonly DestinationGuide[] Catalog = [
        new("ea","EA app / FC 26",@"Juegos\EA Games","Destino de juegos",
            "En EA app abre Biblioteca, selecciona un juego y su descarga. Antes de confirmar, selecciona la ubicación de instalación propuesta. " +
            "Para juegos existentes consulta la ayuda oficial; no muevas carpetas durante descargas.",
            "Comprueba la ubicación en EA app y que el juego abre. " +
            "El cliente, servicios y temporales pueden seguir en C.",
            "https://help.ea.com/en/articles/platforms/download-and-play-ea-app-games/"),
        new("steam","Steam",@"Juegos\Steam","Biblioteca de juegos",
            "En Steam abre Parámetros / Almacenamiento. Añade una biblioteca en la unidad preferida con +. " +
            "Para un juego existente utiliza Mover desde esa pantalla y selecciona la biblioteca. Respalda partidas antes de mover.",
            "Verifica la biblioteca real y la integridad del juego con Steam. " +
            "Si Steam elige otra subcarpeta, registra esa ruta real.",
            "https://help.steampowered.com/es/faqs/view/4BD4-4528-6B2E-8327"),
        new("obs","OBS Studio",@"Videos\OBS","Grabaciones",
            "Detén cualquier grabación. En Ajustes / Salida, cambia Ruta de grabación (en modo avanzado, pestaña Grabación). " +
            "No modifica perfiles ni grabaciones anteriores.",
            "Haz una grabación breve y comprueba el destino real.",
            "https://obsproject.com/kb/standard-recording-output-guide"),
        new("vscode","Visual Studio Code",@"Programas\VSCode","Modo portable opcional",
            "La modalidad portable es una distribución ZIP independiente; no conviertas la instalación User/System existente. " +
            "Consulta las instrucciones oficiales y respalda extensiones y ajustes. ConfigMiPC no descarga ni instala esa distribución.",
            "Abre la distribución portable y comprueba su carpeta data y su funcionamiento antes de retirar cualquier versión previa.",
            "https://code.visualstudio.com/docs/setup/portable"),
        new("npm","Node.js / npm",@"Cache\NPM","Caché npm",
"ConfigMiPC puede configurar NPM_CONFIG_CACHE en el entorno de usuario con autorización y registro reversible. No mueve ni borra la caché anterior.",
"Abre una nueva terminal y ejecuta npm config get cache. La configuración de proyecto puede prevalecer.",
            "https://docs.npmjs.com/cli/using-npm/config/","npm"),
        new("pip","Python / pip",@"Cache\PIP","Caché pip",
"ConfigMiPC puede configurar PIP_CACHE_DIR en el entorno de usuario con autorización y registro reversible. No mueve ni borra la caché anterior.",
"Abre una nueva terminal y ejecuta python -m pip cache dir. Verifica la ruta en el entorno que utilizas.",
            "https://pip.pypa.io/en/stable/topics/caching/","pip"),
        new("uv", "Python / uv", @"Cache\UV", "Caché uv",
            "Configura UV_CACHE_DIR solo si utilizas uv; cierra antes sus procesos. " +
            "El rendimiento puede disminuir si los entornos están en otro volumen.",
            "En una nueva terminal ejecuta uv cache dir.",
            "https://docs.astral.sh/uv/concepts/cache/", "uv"),
        new("nuget-http","NuGet / caché HTTP",@"Cache\NUGET-HTTP","Caché HTTP",
"Configura NUGET_HTTP_CACHE_PATH. No mueve paquetes globales ni borra caché anterior.",
"En una nueva terminal ejecuta dotnet nuget locals http-cache --list.",
            "https://learn.microsoft.com/en-us/nuget/consume-packages/managing-the-global-packages-and-cache-folders","nuget-http")
    ];
    internal static DestinationGuide Find(string id) => Catalog.Single(x => x.Id == id);
    private static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static string Destination(DestinationGuide g, VolumeInfo target)
    {
        var known = Find(g.Id);
        if (known != g)
            throw new IOException("Guía no reconocida.");
        return Path.Combine(target.Root, known.Relative);
    }
    private static string Key(DestinationGuide g, VolumeInfo target, string path) => g.Id + "|" + MigrationNative.VolumeId(target.Root) + "|" +
        path.ToUpperInvariant();
    internal static DestinationRow[] Read()
    {
        VolumeInfo? target = null;
        try
        {
            target = PreferredPaths.Target();
        }
        catch { }
        var feedback = OptimizationFeedback.Read();
        return Catalog.Select(g =>
        {
            if (target is null)
                return new DestinationRow(g, "Sin unidad verificada", "Pendiente", "Selecciona la unidad secundaria.");
            var path = Destination(g, target);
            bool exists = false;
            try
            {
                PreferredPaths.CheckDirectory(path);
                exists = true;
            }
            catch { }
            var configured = g.Tool.Length > 0 && Equal(CacheService.Current(g.Tool), path);
            var review = feedback.FirstOrDefault(x => x.Category == "Destino de aplicación" && x.Subject.StartsWith(g.Id + "|" +
                MigrationNative.VolumeId(target.Root) + "|", StringComparison.Ordinal) && x.Verdict == "Útil");
            return new DestinationRow(g, path, configured && exists ? "Variable configurada" : exists ? "Carpeta preparada" : "Pendiente",
review is null ? "Sin comprobación declarada" : "Comprobación declarada: " + review.Subject[(review.Subject.LastIndexOf('|') + 1)..] + " · " +
                review.Date.ToLocalTime().ToString("g") + "; no confirma vigencia");
        }).ToArray();
    }
    internal static string Prepare(string id, string expected, bool configure)
    {
        var guide = Find(id);
        var target = PreferredPaths.Target();
        var path = Destination(guide, target);
        if (!Equal(path, expected))
            throw new IOException("Cambió el destino; revisa de nuevo.");
        if (configure && guide.Tool.Length == 0)
            throw new IOException("Este destino solo admite configuración guiada.");
        PreferredPaths.EnsureSafeDirectory(path, target);
        if (configure && !Equal(CacheService.Current(guide.Tool), path))
            CacheService.Configure(guide.Tool, path);
        LocalHistory.Add("Destino de aplicación", guide.Name,
            configure ? "Variable de usuario verificada; uso real pendiente" : "Carpeta preparada; configuración de aplicación pendiente");
        return path;
    }
    internal static void RecordObservation(string id, string actual)
    {
        var guide = Find(id);
        var target = PreferredPaths.Target();
        var path = ProgramLocations.LocalPath(actual) ?? throw new IOException("Ruta local no válida.");
        if (!Equal(Path.GetPathRoot(path), target.Root) || Equal(path, target.Root))
            throw new IOException("La ruta debe estar dentro de la unidad preferida.");
        PreferredPaths.CheckDirectory(path);
        // This is a user-declared observation, not a proof of the application's effective setting.
        OptimizationFeedback.Set("Destino de aplicación", Key(guide, target, path), "Útil");
        LocalHistory.Add("Destino de aplicación", guide.Name, "Comprobación declarada por usuario; no certifica uso actual");
    }
}
