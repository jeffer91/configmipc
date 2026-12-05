using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record DestinationCheck(string Id, string Name, string Expected, string Actual, string Status, string Detail, bool Alert);
internal static class DestinationVerification
{
    private const string Category = "Ruta autorizada";
    private static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static string[] Ids => DownloadService.Routes.Select(r => "folder:" + r.Name).Concat(CacheService.Tools.Select(t => "cache:" + t)).ToArray();
    private static (string Name, string Relative, Func<string?> Current) Spec(string id)
    {
        if (id.StartsWith("folder:", StringComparison.Ordinal))
        {
            var route = DownloadService.Route(id[7..]);
            return (route.Label, route.DestinationName, () => DownloadService.Current(route.Name));
        }
        if (id.StartsWith("cache:", StringComparison.Ordinal))
        {
            var tool = id[6..];
            return (CacheService.Variable(tool), CacheService.Relative(tool), () => CacheService.Current(tool));
        }
        throw new IOException("Destino no admitido.");
    }
    private static string Subject(string id, string volume, string path) => id + "|" + volume + "|" + path;
    private static OptimizationRating? Latest(string id, OptimizationRating[] feedback) => feedback.Where(x => x.Category == Category && x.Subject.StartsWith(id + "|", StringComparison.Ordinal)).OrderByDescending(x => x.Date).FirstOrDefault();
    internal static void Remember(string id, string expected)
    {
        var spec = Spec(id);
        var target = PreferredPaths.Target();
        var volume = MigrationNative.VolumeId(target.Root);
        var dest = Path.Combine(target.Root, spec.Relative);
        if (!Equal(dest, expected) || !Equal(spec.Current(), dest))
            throw new IOException("No se confirma el destino actual.");
        PreferredPaths.CheckDirectory(dest);
        OptimizationFeedback.Set(Category, Subject(id, volume, dest), "Útil");
    }
    internal static void StopTracking(string id)
    {
        _ = Spec(id);
        var previous = Latest(id, OptimizationFeedback.Read());
        if (previous is not null && previous.Verdict == "Útil")
            OptimizationFeedback.Set(Category, previous.Subject, "Reevaluar");
    }
    // Pure classification: imported preferences are expectations, never authorization to mutate.
    internal static DestinationCheck Evaluate(string id, string name, string expected, string? actual, string? recordedVolume, string? currentVolume, bool exists)
    {
        if (recordedVolume is null)
            return new(id, name, expected, actual ?? "No configurado", "Sin referencia autorizada", "Se puede revisar el ajuste, pero Guardian no presume que fue autorizado.", false);
        if (currentVolume is null || !Equal(recordedVolume, currentVolume))
            return new(id, name, expected, actual ?? "No configurado", "Unidad pendiente de revisión", "No se confirmó el volumen original; no se cambia nada.", false);
        if (!Equal(actual, expected))
            return new(id, name, expected, actual ?? "No configurado", "Destino cambiado", "La configuración difiere de la referencia autorizada; revisar antes de modificar.", true);
        if (!exists)
            return new(id, name, expected, actual!, "Carpeta no verificada", "La variable o ruta coincide, pero la carpeta no pudo validarse.", true);
        return new(id, name, expected, actual!, "Configuración coincide", "Ruta y carpeta comprobadas; no demuestra dónde escribe cada aplicación.", false);
    }
    internal static DestinationCheck[] Read()
    {
        VolumeInfo? target = null;
        string? volume = null;
        try
        {
            target = PreferredPaths.Target();
            volume = MigrationNative.VolumeId(target.Root);
        }
        catch { }
        var feedback = OptimizationFeedback.Read();
        var rows = new List<DestinationCheck>();
        foreach (var id in Ids)
        {
            var spec = Spec(id);
            var latest = Latest(id, feedback);
            var recorded = latest is { Verdict: "Útil" } ? latest.Subject.Split('|') : Array.Empty<string>();
            string? storedVolume = recorded.Length == 3 ? recorded[1] : null;
            var expected = target is null ? "Sin unidad verificada" : Path.Combine(target.Root, spec.Relative);
            // A reference must match the fixed relative path for the currently validated target.
            try
            {
                var actual = spec.Current();
                bool exists = false;
                if (target is not null && Equal(actual, expected))
                    try
                    {
                        PreferredPaths.CheckDirectory(expected);
                        exists = true;
                    }
                    catch { }
                var checkedVolume = recorded.Length == 3 && Equal(recorded[2], expected) ? volume : null;
                rows.Add(Evaluate(id, spec.Name, expected, actual, storedVolume, checkedVolume, exists));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or System.Security.SecurityException)
            {
                rows.Add(new(id, spec.Name, expected, "Sin comprobar", "Consulta no confirmada", "No se pudo leer el ajuste actual.", false));
            }
        }
        return rows.ToArray();
    }
}
