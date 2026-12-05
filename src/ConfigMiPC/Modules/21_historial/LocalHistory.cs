using System.IO;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record HistoryItem(DateTimeOffset Date, string Kind, string Subject, string State, string? Detail = null);
internal sealed record SettingChange(string File, string Kind, DateTimeOffset Date, string? Old, string New, string State, string? Variable = null, string? Volume = null)
{
    public string Subject => Variable ?? Kind;
}
internal static class LocalHistory
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
    private static string Events => Path.Combine(Folder, "events");
    internal static void Add(string kind, string subject, string state)
    {
        var now = DateTimeOffset.Now;
        LocalDatabase.Default.Append(now, new HistoryItem(now, kind, subject, state));
    }
    internal static SettingChange[] Changes()
    {
        var list = new List<SettingChange>();
        foreach (var kind in new[] { "download-history", "cache-history" })
        {
            var dir = Path.Combine(Folder, kind);
            if (!Directory.Exists(dir))
                continue;
            foreach (var p in Directory.EnumerateFiles(dir, "*.json").Take(5000))
            {
                try
                {
                    if (new FileInfo(p).Length > 65536 || (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    using var doc = JsonDocument.Parse(File.ReadAllText(p));
                    var d = doc.RootElement;
                    var old = d.GetProperty("Old").GetString();
                    var next = d.GetProperty("New").GetString();
                    if (next is null)
                        continue;
                    list.Add(new(p, kind, d.GetProperty("Date").GetDateTimeOffset(), old, next, d.GetProperty("State").GetString() ?? "", d.TryGetProperty("Variable", out var v) ? v.GetString() : null, d.TryGetProperty("Volume", out var volume) ? volume.GetString() : null));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
            }
        }
        return list.OrderByDescending(x => x.Date).ToArray();
    }
    internal static HistoryItem[] Read()
    {
        var items = new List<HistoryItem>(LocalDatabase.Default.Events<HistoryItem>());
        items.AddRange(OperationJournal.Read().Select(x => new HistoryItem(x.Updated, "Operaciones", x.Label, x.State, x.Detail)));
        if (Directory.Exists(Events))
            foreach (var p in Directory.EnumerateFiles(Events, "*.json").Take(2500))
            {
                try
                {
                    if (new FileInfo(p).Length <= 65536)
                    {
                        var r = JsonSerializer.Deserialize<HistoryItem>(File.ReadAllText(p));
                        if (r is not null)
                            items.Add(r);
                    }
                }
                catch (IOException) { }
                catch (JsonException) { }
            }
        items.AddRange(MigrationService.Records().Select(x => new HistoryItem(x.Date, "Traslado", x.Source, x.Stage, x.Destination)));
        items.AddRange(CleanupService.History().Select(x => new HistoryItem(x.Date, "Limpieza", x.Path, x.State, x.Detail)));
        items.AddRange(Changes().Select(x => new HistoryItem(x.Date, x.Subject, x.New, x.State, x.Old)));
        try
        {
            items.AddRange(GuardianStore.State().Alerts.Select(x => new HistoryItem(x.Date, "Guardian / " + x.Kind, x.Path ?? "", x.Message, x.Destination)));
        }
        catch (IOException) { }
        catch (JsonException) { }
        items.AddRange(UninstallReview.History().Select(x => new HistoryItem(x.Date, "Desinstalación", x.App.Name, x.State, x.App.Location)));
        items.AddRange(PerformanceReview.History().Select(x => new HistoryItem(x.Date, "Rendimiento", "Captura manual", "Medición", string.Join("; ", x.Findings))));
        items.AddRange(StartupReview.History().Select(x => new HistoryItem(x.Date, "Inicio de Windows", x.Entry.Name, x.State)));
        items.AddRange(ResidueRecovery.History().Select(x => new HistoryItem(x.Date, "Residuo recuperable", x.File.Path, x.State, x.Backup)));
        items.AddRange(ResidueRetirement.History().Select(x => new HistoryItem(x.Date, "Retiro de carpeta", x.Program, x.State, x.Path)));
        items.AddRange(GamingClosureJournal.History().Select(x => new HistoryItem(x.Date, "Gaming / cierre", x.App.Name, x.State, x.Game.Name)));
        items.AddRange(OptimizationOutcome.History().Select(x => new HistoryItem(x.Date, "Resultado de optimización", x.Action + " / " + x.Metric, x.Verdict, $"{x.Change:+0.0;-0.0;0.0} pp; comparación declarada equivalente")));
        items.AddRange(OptimizationFeedback.Read().Select(x => new HistoryItem(x.Date, "Valoración / " + x.Category, x.Subject, x.Verdict)));
        return items.OrderByDescending(x => x.Date).Take(1000).ToArray();
    }
}
