using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;

// B1.0: fixed synthetic RC14 payloads. Never regenerate from the current
// models during normal tests: the fixture is the independent contract.
internal static class PersistenceCompatibilityTests
{
    internal static void Run(Action<bool, string> assert)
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
                if (!keys.Add(key))
                    throw new InvalidOperationException("Contrato duplicado: " + key);
                var raw = snapshots.GetProperty(key).GetRawText();
                if (legacyName is not null)
                {
                    var legacy = Path.Combine(folder, legacyName);
                    File.WriteAllText(legacy, raw);
                    var imported = db.Read<T>(key, legacy);
                    Equal(raw, imported, key + " importación JSON anterior");
                    assert(File.ReadAllText(legacy) == raw, key + " conserva archivo anterior");
                }
                else
                    db.WriteBatch(new Dictionary<string, string> { [key] = raw });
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
            Check<HealthSnapshot>("computer-health");
            Check<MonitorSession>("continuous-monitor-rc13");
            Check<MonitorSession[]>("continuous-monitor-history");
            Check<string[]>("extra-programs");
            Check<ProgramEntry[]>("extra-programs-v2");
            Check<FolderGrowthSnapshot[]>("folder-growth-v1");
            Check<GamingAuthorization>("gaming-authorization");
            Check<GamingChange>("gaming-change");
            Check<GamingReading[]>("gaming-review");
            Check<GuardianState>("guardian-state", "guardian-state.json");
            // RC14 keeps HardwareReview private inside MainWindow. Locate the
            // actual model, not a duplicate DTO that could hide schema changes.
            var hardwareType = new[] { typeof(ConfigMiPC.MainWindow).Assembly, typeof(GuardianSettings).Assembly }
                .Distinct().SelectMany(a => a.GetTypes()).Single(t => t.Name == "HardwareReview");
            keys.Add("hardware-review");
            var hardwareRaw = snapshots.GetProperty("hardware-review").GetRawText();
            db.WriteBatch(new Dictionary<string, string> { ["hardware-review"] = hardwareRaw });
            var hardware = JsonSerializer.Deserialize(db.Read<JsonElement>("hardware-review").GetRawText(), hardwareType);
            Equal(hardwareRaw, hardware, "hardware-review lectura RC14");
            db.Write("hardware-review", hardware);
            Equal(hardwareRaw, JsonSerializer.Deserialize(new LocalDatabase(dbPath).Read<JsonElement>("hardware-review").GetRawText(), hardwareType),
                "hardware-review escritura y reapertura");
            Check<OutcomeRow[]>("optimization-outcomes");
            Check<PerformanceReading[]>("performance-review");
            Check<ProgramLocationSnapshot>("program-location-snapshot");
            Check<Dictionary<string, string>>("program-results");
            Check<ResidueBaseline[]>("residue-baselines");
            Check<ResidueCopy[]>("residue-recovery");
            Check<ResidueRetirementEvent[]>("residue-retirement");
            Check<StartupBackup[]>("startup-backups");
            Check<StorageAnomalyState>("storage-anomalies-v1");
            Check<StorageSample[]>("storage-history", "storage-history.json");
            Check<SystemStorageSnapshot>("system-storage-review");
            Check<UninstallReviewRecord[]>("uninstall-review");
            assert(keys.SetEquals(snapshots.EnumerateObject().Select(p => p.Name)),
                "Todos los snapshots de la matriz RC14 tienen una prueba");
            var target = root.GetProperty("target").GetRawText();
            Equal(target, JsonSerializer.Deserialize<TargetPreference>(target), "target.json");
            var archive = root.GetProperty("archive").GetRawText();
            Equal(archive, JsonSerializer.Deserialize<PreferenceArchiveData>(archive), "respaldo de preferencias");
            // Read a pre-VolumeGuid target and a pre-recovery profile without writing
            // the real LocalApplicationData directory.
            Equal("""{"Root":"D:\\\\","Serial":"12345678","VolumeGuid":null}""",
                JsonSerializer.Deserialize<TargetPreference>("""{"Root":"D:\\\\","Serial":"12345678"}"""),
                "target.json anterior a VolumeGuid");
            var legacy = root.GetProperty("legacy");
            var profile = legacy.GetProperty("profile.json").GetRawText();
            Equal(profile, JsonSerializer.Deserialize<UsageProfile>(profile), "profile.json");
            Equal("""{"Name":"Trabajo","BeforePlan":null,"AppliedPlan":null}""",
                JsonSerializer.Deserialize<UsageProfile>("""{"Name":"Trabajo"}"""), "profile.json anterior");
            var verification = legacy.GetProperty("folder-verification.json");
            var routes = verification.GetProperty("Results").Deserialize<DownloadService.RouteResult[]>()!;
            Equal(verification.GetProperty("Results").GetRawText(), routes, "folder-verification.json resultados");
            assert(routes.Length == 6 && routes.All(r => r.Verified) &&
                routes.Select(r => r.Folder).SequenceEqual(DownloadService.Routes.Select(r => r.Label)),
                "Contrato RC14: seis carpetas personales");
            // These readers enforce protected-directory policies. Use a unique
            // directory beside the test binary rather than the user's hidden AppData.
            var archiveFolder = Path.Combine(AppContext.BaseDirectory, "archive-contract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(archiveFolder);
            try
            {
                var archivePath = Path.Combine(archiveFolder, "preferences.json");
                File.WriteAllText(archivePath, archive);
                Equal(archive, PreferenceArchive.Read(archivePath), "lector real de respaldo de preferencias");
                var backupRaw = root.GetProperty("backupPayload").GetRawText();
                var bytes = System.Text.Encoding.UTF8.GetBytes(backupRaw);
                var envelope = new BackupEnvelope(Convert.ToBase64String(bytes),
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
                var backupPath = Path.Combine(archiveFolder, "backup.json");
                File.WriteAllText(backupPath, JsonSerializer.Serialize(envelope));
                Equal(backupRaw, BackupService.Read(backupPath), "lector real de respaldo con SHA-256");
                File.WriteAllText(backupPath, JsonSerializer.Serialize(envelope with
                {
                    Sha256 = new string('0', 64)
                }));
                bool rejected = false;
                try
                {
                    _ = BackupService.Read(backupPath);
                }
                catch (IOException) { rejected = true; }
                assert(rejected, "Contrato RC14: respaldo alterado rechazado");
            }
            finally { Directory.Delete(archiveFolder, true); }
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString()))
            {
                connection.Open();
                string[] Columns(string table)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = "PRAGMA table_info(" + table + ")";
                    using var reader = command.ExecuteReader();
                    var columns = new List<string>();
                    while (reader.Read())
                        columns.Add(reader.GetString(1) + ":" + reader.GetString(2) + ":" + reader.GetInt64(3) + ":" + reader.GetInt64(5));
                    return columns.ToArray();
                }
                assert(Columns("snapshots").SequenceEqual(new[] { "name:TEXT:0:1", "payload:TEXT:1:0", "changed:TEXT:1:0" }),
                    "Contrato RC14: esquema SQLite snapshots");
                assert(Columns("events").SequenceEqual(new[] { "id:INTEGER:0:1", "date:TEXT:1:0", "payload:TEXT:1:0" }),
                    "Contrato RC14: esquema SQLite events");
            }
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
