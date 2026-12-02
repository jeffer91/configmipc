using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace ConfigMiPC.Modules;
internal static class RecommendationPolicy
{
    private const string Category="Recomendación";
    // Never hide warnings about storage, security, recovery or failures using feedback.
    internal static bool Optional(GuardianAlert alert)=>alert.Kind is "Archivo" or "Programas" or "Desinstalación posible" or "Mantenimiento";
    internal static string Key(GuardianAlert alert)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{alert.Kind,alert.Message,Path=alert.Path?.ToUpperInvariant(),Destination=alert.Destination?.ToUpperInvariant(),alert.Bytes}))));
    internal static bool Dismissed(GuardianAlert alert,OptimizationRating[] ratings)=>Optional(alert)&&ratings.Any(x=>x.Category==Category&&x.Subject==Key(alert)&&x.Verdict=="No útil");
    internal static bool Visible(GuardianAlert alert,RuleSettings rules,OptimizationRating[] ratings)=>!Dismissed(alert,ratings)&&(alert.Kind!="Archivo"||alert.Path is null||(!RuleStore.Excluded(alert.Path,rules)&&rules.Level!=1));
    internal static void Set(GuardianAlert alert,bool dismiss)
    {
        if(!Optional(alert))throw new InvalidOperationException("Este aviso no admite descarte por aprendizaje.");
        OptimizationFeedback.Set(Category,Key(alert),dismiss?"No útil":"Reevaluar");
        LocalHistory.Add("Aprendizaje",alert.Kind,dismiss?"No repetir recomendación idéntica por decisión explícita.":"Reevaluación autorizada.");
    }
}
