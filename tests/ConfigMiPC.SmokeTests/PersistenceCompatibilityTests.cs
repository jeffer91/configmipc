using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ConfigMiPC.Core;
using ConfigMiPC.Modules;

// B1.0: fixed synthetic RC14 payloads. Never regenerate from the current
// models during normal tests: the fixture is the independent contract.
internal static class PersistenceCompatibilityTests
{
    internal static void Run(Action<bool,string> assert)
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "rc14-contracts.json");
        using var fixture = JsonDocument.Parse(File.ReadAllText(fixturePath));
        var root = fixture.RootElement;
        var snapshots = root.GetProperty("snapshots");
        var folder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-contract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var dbPath = Path.Combine(folder, "compatibility.db");
            var db = new LocalDatabase(dbPath);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            void Check<T>(string key, string? legacyName = null)
            {
                if (!keys.Add(key)) throw new InvalidOperationException("Contrato duplicado: " + key);
                var raw = snapshots.GetProperty(key).GetRawText();
                if (legacyName is not null)
                {
                    var legacy = Path.Combine(folder, legacyName);
                    File.WriteAllText(legacy, raw);
                    var imported = db.Read<T>(key, legacy);
                    Equal(raw, imported, key + " importación JSON anterior");
                    assert(File.ReadAllText(legacy) == raw, key + " conserva archivo anterior");
                }
                else db.WriteBatch(new Dictionary<string,string> { [key] = raw });
                var read = new LocalDatabase(dbPath).Read<T>(key);
                Equal(raw, read, key + " lectura RC14");
                db.Write(key, read);
                Equal(raw, new LocalDatabase(dbPath).Read<T>(key), key + " escritura y reapertura");
            }
            void Equal<T>(string raw, T value, string label)
            {
                var actual = JsonSerializer.Serialize(value);
                assert(JsonNode.DeepEquals(JsonNode.Parse(raw), JsonNode.Parse(actual)),
                    "Contrato RC14: " + label + " (nombres, tipos, estructura y valores)");
            }
            Check<GuardianSettings>("guardian-settings", "guardian-settings.json");
            Check<RuleSettings>("rules", "rules.json");
            Check<GamingPreference[]>("gaming-preferences");
            Check<OptimizationPolicy>("optimization-policy");
            Check<OptimizationChange[]>("optimization-journal");
            Check<OptimizationState>("optimization-state");
            Check<LegacyPowerChange>("processor-limit-recovery");
            Check<OperationRecord[]>("operation-journal");
            Check<string[]>("wizard-selected");
            Check<WizardCheckpoint>("wizard-progress");
            Check<string[]>("install-remaining");
            Check<string[]>("upgrade-remaining");
            Check<bool>("dashboard-dark");
            Check<UsagePreference[]>("guardian-usage-preferences");
            Check<OptimizationRating[]>("optimization-feedback");
            assert(keys.SetEquals(snapshots.EnumerateObject().Select(p => p.Name)),
                "Todos los snapshots del primer lote tienen una prueba");
            var target = root.GetProperty("target").GetRawText();
            Equal(target, JsonSerializer.Deserialize<TargetPreference>(target), "target.json");
            var archive = root.GetProperty("archive").GetRawText();
            Equal(archive, JsonSerializer.Deserialize<PreferenceArchiveData>(archive), "respaldo de preferencias");
            var history = root.GetProperty("history").GetRawText();
            var item = JsonSerializer.Deserialize<HistoryItem>(history)!;
            db.Append(item.Date, item);
            Equal(history, new LocalDatabase(dbPath).Events<HistoryItem>().Single(), "events: historial");
            db.Write<LegacyPowerChange?>("processor-limit-recovery", null);
            assert(db.Read<LegacyPowerChange>("processor-limit-recovery") is null,
                "Registro de recuperación nulo sigue siendo compatible");
        }
        finally { Directory.Delete(folder, true); }
    }
}
