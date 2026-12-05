using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GamingPreference(string Game, bool Energy, bool Priority, bool AutoRestore, string[]? CloseSuggestions = null, bool AdaptiveReview = false);
internal static class GamingPreferences
{
    private const string Key = "gaming-preferences";
    internal static string Canonical(string game) => game.ToUpperInvariant() switch
    {
        "FC26" or "FC26TRIAL" => "FC26",
        "POKEMMO" => "PokeMMO",
        _ => throw new ArgumentException("Juego no reconocido.")
    };
    internal static GamingPreference Load(string game)
    {
        var key = Canonical(game);
        return (LocalDatabase.Default.Read<GamingPreference[]>(Key) ?? []).FirstOrDefault(x => x.Game == key) ?? new(key, false, false, true);
    }
    internal static string[] NormalizeSuggestions(IEnumerable<string> names) => names.Where(GamingApplications.Supported).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToArray();
    internal static void RememberClosures(string game, IEnumerable<string> names)
    {
        var pref = Load(game);
        var rows = LocalDatabase.Default.Read<GamingPreference[]>(Key) ?? [];
        LocalDatabase.Default.Write(Key, rows.Where(x => x.Game != pref.Game).Append(pref with
        {
            CloseSuggestions = NormalizeSuggestions(names)
        }).ToArray());
        LocalHistory.Add("Gaming", pref.Game, "Sugerencias de cierre recordadas; requieren autorización en cada sesión.");
    }
    internal static void Save(string game, bool energy, bool priority, bool autoRestore, bool adaptiveReview = false)
    {
        var key = Canonical(game);
        var rows = LocalDatabase.Default.Read<GamingPreference[]>(Key) ?? [];
        LocalDatabase.Default.Write(Key, rows.Where(x => x.Game != key).Append(new GamingPreference(key, energy, priority, autoRestore, Load(key).CloseSuggestions, adaptiveReview)).ToArray());
        LocalHistory.Add("Gaming", key, "Preferencias guardadas; no se aplicaron ajustes.");
    }
}
