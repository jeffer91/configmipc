using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace ConfigMiPC.Core;

internal sealed record WizardCheckpoint(string Catalog, int Page);
internal static class WizardProgress
{
    internal static string CatalogKey(IEnumerable<string> entries) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entries))));
    internal static int Resume(WizardCheckpoint? saved, string catalog, int pages) => saved is not null && saved.Catalog == catalog ? Math.Clamp(saved.Page, 0, Math.Max(0, pages)) : 0;
    internal static void Save(string catalog, int page, IEnumerable<string> selected, LocalDatabase? db = null)
    {
        (db ?? LocalDatabase.Default).WriteBatch(new Dictionary<string, string>
        {
            ["wizard-selected"] = JsonSerializer.Serialize(selected.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()),
            ["wizard-progress"] = JsonSerializer.Serialize(new WizardCheckpoint(catalog, page))
        });
    }
}
