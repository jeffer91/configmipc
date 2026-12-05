using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace ConfigMiPC.Modules;

internal static class RecommendationPolicy
{
    private const string Category = "Recomendación";
    // Never hide warnings about storage, security, recovery or failures using feedback.
    internal static bool Optional(GuardianAlert alert) => alert.Kind is "Archivo" or "Programas" or "Desinstalación posible" or "Mantenimiento";
    private static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    internal static string Key(GuardianAlert alert)
    {
        // Older recommendations retain their existing keys. New file observations have
        // modification evidence, independent of whether the watcher or audit found them.
        if (alert.Kind == "Archivo" && alert.Path is not null && alert.ModifiedUtc is DateTime modified)
            return Digest(new
            {
                alert.Kind,
                Path = alert.Path.ToUpperInvariant(),
                Destination = alert.Destination?.ToUpperInvariant(),
                alert.Bytes,
                ModifiedUtc = modified.ToUniversalTime()
            });
        return Digest(new
        {
            alert.Kind,
            alert.Message,
            Path = alert.Path?.ToUpperInvariant(),
            Destination = alert.Destination?.ToUpperInvariant(),
            alert.Bytes
        });
    }
    internal static bool Equivalent(GuardianAlert a, GuardianAlert b) => a.Kind == b.Kind && Key(a) == Key(b);
    internal static bool Dismissed(GuardianAlert alert, OptimizationRating[] ratings) => Optional(alert) && ratings.Any(x => x.Category == Category && x.Subject == Key(alert) && x.Verdict == "No útil");
    internal static bool Visible(GuardianAlert alert, RuleSettings rules, OptimizationRating[] ratings) => !Dismissed(alert, ratings) && (alert.Kind != "Archivo" || alert.Path is null || (!RuleStore.Excluded(alert.Path, rules) && rules.Level != 1));
    internal static void Set(GuardianAlert alert, bool dismiss)
    {
        if (!Optional(alert))
            throw new InvalidOperationException("Este aviso no admite descarte por aprendizaje.");
        OptimizationFeedback.Set(Category, Key(alert), dismiss ? "No útil" : "Reevaluar");
        LocalHistory.Add("Aprendizaje", alert.Kind, dismiss ? "No repetir recomendación idéntica por decisión explícita." : "Reevaluación autorizada.");
    }
}
