using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record OptimizationRating(string Category, string Subject, string Verdict, DateTimeOffset Date);
internal static class OptimizationFeedback
{
    internal static OptimizationRating[] Read() => LocalDatabase.Default.Read<OptimizationRating[]>("optimization-feedback") ?? [];
    internal static void Set(string category, string subject, string verdict)
    {
        if (verdict is not ("Útil" or "No útil" or "Reevaluar"))
            throw new ArgumentException("Valoración inválida.");
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 4096)
            throw new ArgumentException("Elemento inválido.");
        var rows = Read().Where(x => x.Category != category || !string.Equals(x.Subject, subject, StringComparison.OrdinalIgnoreCase));
        LocalDatabase.Default.Write("optimization-feedback", rows.Prepend(new OptimizationRating(category, subject, verdict, DateTimeOffset.Now)).Take(1000).ToArray());
    }
    internal static string Advice(string category, string subject, OptimizationRating[]? snapshot = null)
    {
        var rating = (snapshot ?? Read()).FirstOrDefault(x => x.Category == category && string.Equals(x.Subject, subject, StringComparison.OrdinalIgnoreCase));
        return rating?.Verdict switch
        {
            "Útil" => "Valoración anterior: útil; revisar condiciones actuales.",
            "No útil" => "No repetir como recomendación preferente; revisar o restaurar si procede.",
            _ => "Sin preferencia vigente."
        };
    }
}
