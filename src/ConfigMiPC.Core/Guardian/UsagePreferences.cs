using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record UsagePreference(string Key, DateTimeOffset Date);
internal static class UsagePreferences
{
    internal static UsagePreference[] Read() => LocalDatabase.Default.Read<UsagePreference[]>("guardian-usage-preferences") ?? [];
    internal static void Set(string key, bool keep)
    {
        var rows = Read().Where(x => !string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        LocalDatabase.Default.Write("guardian-usage-preferences", (keep ? rows.Prepend(new UsagePreference(key, DateTimeOffset.Now)) : rows).Take(5000).ToArray());
    }
}
