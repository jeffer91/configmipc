using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum HomeTone { Good, Notice, Urgent }
internal sealed record HomeMessage(string Title, string Detail, HomeTone Tone, bool FreeSpace = false);

// Traduce las mediciones a un solo mensaje sencillo. No mide, no guarda y no cambia nada.
internal static class HomeSummary
{
    private const double FreeGoal = .40;
    // improvements: null mientras se revisa.
    internal static HomeMessage Build(VolumeInfo? system, double? cpu, double? memory, int? improvements, string? game = null)
    {
        double? free = system is { TotalBytes: > 0 } ? (double)system.FreeBytes / system.TotalBytes : null;
        var level = system is null ? "" : SystemStorageReview.Level(system.FreeBytes, system.TotalBytes);
        if (game is not null)
            return new("Estás jugando", $"Todo lo pesado espera a que cierres {game}.", HomeTone.Good);
        if (level is "CRÍTICO" or "ALERTA")
            return new("Necesitas más espacio", improvements > 0 ? Found(improvements.Value) : $"El disco {Letter(system!)} se está llenando.", HomeTone.Urgent, true);
        if (improvements is null)
            return new("Hola", "Pulsa Analizar para ver cómo está tu PC.", HomeTone.Good, free < FreeGoal);
        if (improvements > 0)
            return new(improvements == 1 ? "Encontré 1 problema" : $"Encontré {improvements} problemas", improvements == 1 ? "Pulsa Optimizar y lo corrijo." : "Pulsa Optimizar y los corrijo.", HomeTone.Notice, free < FreeGoal);
        if (memory >= 90)
            return new("Tu PC está muy cargada", "Cierra los programas que no estés usando.", HomeTone.Notice);
        if (cpu >= 85)
            return new("Tu PC está trabajando mucho", "Es normal si usas programas pesados.", HomeTone.Notice);
        if (free is null)
            return new("Hola", "No se pudo leer el espacio del disco.", HomeTone.Notice);
        return free < FreeGoal
            ? new("Tu PC está bien", "Solo conviene liberar un poco de espacio.", HomeTone.Good, true)
            : new("Todo está bien", "No tienes que hacer nada.", HomeTone.Good);
    }
    private static string Found(int count) => count == 1 ? "Encontré 1 problema. Pulsa Optimizar y lo corrijo." : $"Encontré {count} problemas. Pulsa Optimizar y los corrijo.";
    internal static string Processor(double? value) => value switch
    {
        null => "Sin datos",
        >= 85 => "Muy ocupado",
        >= 60 => "Trabajando",
        _ => "Tranquilo"
    };
    internal static string Memory(double? value) => value switch
    {
        null => "Sin datos",
        >= 90 => "Muy llena",
        >= 75 => "Algo llena",
        _ => "Bien"
    };
    internal static string Space(VolumeInfo volume) => volume.TotalBytes <= 0 ? "Sin datos" : ((double)volume.FreeBytes / volume.TotalBytes) switch
    {
        < .10 => "Casi lleno",
        < .25 => "Algo lleno",
        < .60 => "Con espacio",
        _ => "Muy libre"
    };
    internal static string Letter(VolumeInfo volume) => volume.Root.TrimEnd('\\', ':');
}
