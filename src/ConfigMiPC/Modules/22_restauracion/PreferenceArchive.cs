using System.IO;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record PreferenceArchiveData(int Version, DateTimeOffset Date, TargetPreference? Target, GuardianSettings Guardian,
RuleSettings Rules, GamingPreference[] Games, UsagePreference[] Usage, OptimizationRating[] Feedback, string[] Selected,
    HabitSample[]? Habits = null, OutcomeRow[]? Outcomes = null);
internal static class PreferenceArchive
{
    internal static string Export()
    {
        var target = PreferredPaths.Target();
        var folder = Path.Combine(target.Root, "ConfigMiPC-Respaldo");
        PreferredPaths.EnsureSafeDirectory(folder, target);
        var data = new PreferenceArchiveData(1, DateTimeOffset.Now, PreferenceStore.Load(), GuardianStore.Settings(), RuleStore.Load(),
new[] { GamingPreferences.Load("FC26"), GamingPreferences.Load("PokeMMO") }, UsagePreferences.Read(), OptimizationFeedback.Read(),
            LocalDatabase.Default.Read<string[]>("wizard-selected") ?? [], GuardianStore.State().Habits, OptimizationOutcome.History());
        var path = Path.Combine(folder, "preferencias-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(data, new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > 4 * 1048576)
            throw new IOException("Respaldo demasiado grande.");
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        LocalHistory.Add("Respaldo", path, "Preferencias exportadas; no incluye archivos personales.");
        return path;
    }
    internal static PreferenceArchiveData Read(string path)
    {
        BackupService.LocalPath(path);
        PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Archivo enlazado no admitido.");
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (f.Length > 4 * 1048576)
            throw new IOException("Respaldo demasiado grande.");
        var d = JsonSerializer.Deserialize<PreferenceArchiveData>(f) ?? throw new IOException("Respaldo ilegible.");
        if (d.Version != 1 || d.Guardian is null || d.Rules is null || d.Games is null || d.Usage is null || d.Feedback is null ||
d.Selected is null || d.Games.Length > 2 || d.Usage.Length > 5000 || d.Feedback.Length > 1000 || d.Selected.Length > 500 || (d.Habits?.Length ??
            0) > 1344 || d.Rules.Level is < 1 or > 4 || (d.Rules.Rules?.Length ?? 0) > 500 || (d.Rules.Exceptions?.Length ?? 0) > 500)
            throw new IOException("Formato o límites inválidos.");
        if (d.Games.Any(g => g is null || g.Game is not ("FC26" or "PokeMMO") || (g.CloseSuggestions?.Length ?? 0) > 20 || (g.CloseSuggestions ??
            []).Any(n => !GamingApplications.Supported(n))) || d.Games.Select(g => g.Game).Distinct().Count() != d.Games.Length)
            throw new IOException("Perfiles Gaming inválidos.");
        if (d.Usage.Any(x => x is null || string.IsNullOrWhiteSpace(x.Key)) || d.Feedback.Any(x => x is null ||
string.IsNullOrWhiteSpace(x.Subject) || x.Verdict is not ("Útil" or "No útil" or "Reevaluar")) || d.Selected.Any(x =>
            string.IsNullOrWhiteSpace(x) || x.Length > 300))
            throw new IOException("Preferencias inválidas.");
        if (d.Guardian.MinimumFileMB is < 10 or > 10000 || d.Guardian.AlertGB is < 20 or > 100)
            throw new IOException("Umbrales inválidos.");
        // Rules are suggestions only; imported scopes must be revalidated against current personal directories.
        if ((d.Rules.Rules ?? []).Any(r => r is null) || (d.Rules.Exceptions ?? []).Any(e => e is null) || (d.Habits ?? []).Any(h => h is null))
            throw new IOException("Registro inválido.");
        if ((d.Rules.Rules ?? []).Select(r => r.Id).Distinct().Count() != (d.Rules.Rules?.Length ?? 0) || (d.Rules.Exceptions ?? []).Select(e =>
            e.Id).Distinct().Count() != (d.Rules.Exceptions?.Length ?? 0))
            throw new IOException("Identificadores duplicados en reglas o excepciones.");
        var outcomes = d.Outcomes ?? [];
        if (outcomes.Length > 200 || outcomes.Any(x => x is null || !OptimizationOutcome.Valid(x, DateTimeOffset.Now)) || outcomes.Select(x =>
            x.Id).Distinct().Count() != outcomes.Length || outcomes.Select(x => (x.Before, x.After, x.Metric)).Distinct().Count() != outcomes.Length)
            throw new IOException("Resultados de optimización inválidos.");
        return d;
    }
    internal static (RuleSettings Rules, int Pending) ValidateRules(RuleSettings rules)
    {
        int pending = 0;
        var validRules = (rules.Rules ?? []).Select(r =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(r.Folder) || string.IsNullOrWhiteSpace(r.Extension))
                    throw new IOException("Regla incompleta.");
                var checkedRule = RuleStore.NewRule(r.Folder, r.Extension, r.MinimumMB, r.MinimumAgeDays);
                return checkedRule with
                {
                    Id = r.Id,
                    Enabled = r.Enabled
                };
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException) { pending++;
                return r with { Enabled = false }; }
        }).ToArray();
        var exceptions = (rules.Exceptions ?? []).Select(e =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(e.Path))
                    throw new IOException("Excepción incompleta.");
                return e with
                {
                    Path = RuleStore.ValidateScope(e.Path, e.Folder)
                };
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { pending++; return e with { Enabled = false }; }
        }).ToArray();
        return (rules with
        {
            Rules = validRules,
            Exceptions = exceptions
        }, pending);
    }
    internal static int Import(PreferenceArchiveData data)
    {
        if (GuardianStore.Settings().Enabled || GamingTuning.Pending() is not null)
            throw new IOException("Desactiva Guardian y restaura los ajustes Gaming antes de importar.");
        var db = LocalDatabase.Default;
        // Do not restore old process identities, authorizations, installation status or live Windows changes.
        var settings = data.Guardian with
        {
            Enabled = false,
            StartWithWindows = false,
            Paused = false
        };
        var (rules, pending) = ValidateRules(data.Rules);
        var state = GuardianStore.State();
        if (state.IsRecent)
            throw new IOException("Guardian aún tiene actividad reciente; comprueba que se haya detenido.");
        state.Habits = (data.Habits ?? []).Where(h => h.Date <= DateTimeOffset.Now && h.Date > DateTimeOffset.Now.AddDays(-28)).DistinctBy(h =>
            h.Date.ToUnixTimeSeconds() / 1800).Take(1344).ToArray();
        db.WriteBatch(new Dictionary<string, string>
        {
            ["guardian-settings"] = JsonSerializer.Serialize(settings),
            ["rules"] = JsonSerializer.Serialize(rules),
            ["guardian-state"] = JsonSerializer.Serialize(state),
            ["gaming-preferences"] = JsonSerializer.Serialize(data.Games),
            ["guardian-usage-preferences"] = JsonSerializer.Serialize(data.Usage),
            ["optimization-feedback"] = JsonSerializer.Serialize(data.Feedback),
            ["wizard-selected"] = JsonSerializer.Serialize(data.Selected),
            ["wizard-progress"] = "null",
            ["optimization-outcomes"] = JsonSerializer.Serialize(data.Outcomes ?? OptimizationOutcome.History())
        });
        // The saved drive identity is informational; selecting it again is a separate authorized step.
        LocalHistory.Add(
            "Respaldo",
            "Preferencias",
            $"Importadas; {pending} reglas/excepciones sin validar quedaron deshabilitadas. " +
            "Guardian desactivado y unidad pendiente de revisión.");
        return pending;
    }
}
