using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum HomeAction { None, FreeSpace, Optimize }
internal enum HomeTone { Good, Notice, Urgent }
internal sealed record HomeMessage(string Title, string Detail, HomeAction Action, HomeTone Tone);

// Traduce las mediciones a un solo mensaje sencillo. No mide, no guarda y no cambia nada.
internal static class HomeSummary
{
    private const double FreeGoal = .40;
    internal static HomeMessage Build(VolumeInfo? system, double? cpu, double? memory, int adjustments)
    {
        double? free = system is { TotalBytes: > 0 } ? (double)system.FreeBytes / system.TotalBytes : null;
        var level = system is null ? "" : SystemStorageReview.Level(system.FreeBytes, system.TotalBytes);
        if (level is "CRÍTICO" or "ALERTA")
            return new("Necesitas más espacio", $"El disco {Letter(system!)} se está llenando.", HomeAction.FreeSpace, HomeTone.Urgent);
        if (memory >= 90)
            return new("Tu PC está muy cargada", "Cierra los programas que no estés usando.", HomeAction.None, HomeTone.Notice);
        if (adjustments > 0)
            return new("Tu PC puede ir mejor", adjustments == 1 ? "Hay un ajuste por mejorar." : $"Hay {adjustments} ajustes por mejorar.",
                HomeAction.Optimize, HomeTone.Notice);
        if (free < FreeGoal)
            return new("Tu PC está bien", "Solo conviene liberar un poco de espacio.", HomeAction.FreeSpace, HomeTone.Good);
        if (cpu >= 85)
            return new("Tu PC está trabajando mucho", "Es normal si juegas o usas programas pesados.", HomeAction.None, HomeTone.Notice);
        return free is null
            ? new("Hola", "No se pudo leer el espacio del disco.", HomeAction.None, HomeTone.Notice)
            : new("Tu PC está bien", "No tienes que hacer nada.", HomeAction.None, HomeTone.Good);
    }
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
