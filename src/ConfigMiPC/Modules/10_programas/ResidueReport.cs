using System.IO;
namespace ConfigMiPC.Modules;

internal static class ResidueReport
{
    internal static string Describe(ResidueCandidate[] candidates)
    {
        // Do not sum nested directories: count only distinct outermost fully measured roots.
        var folders = candidates.Where(c => c.Kind is "Carpeta" or "Instalación restante").DistinctBy(c => c.Location, StringComparer.OrdinalIgnoreCase).ToArray();
        var outer = folders.Where(c => !folders.Any(other => !string.Equals(c.Location, other.Location, StringComparison.OrdinalIgnoreCase) && RuleStore.Under(c.Location, other.Location))).ToArray();
        var bytes = outer.Where(c => c.Bytes.HasValue).Sum(c => c.Bytes!.Value);
        return $"{candidates.Length} candidatos · {outer.Count(c => c.Bytes.HasValue)} carpetas medidas · {outer.Count(c => !c.Bytes.HasValue)} sin medición completa. {bytes / 1048576d:N1} MB lógicos medidos, sin sumar carpetas anidadas. No es espacio recuperable garantizado.";
    }
}
