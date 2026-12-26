using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal interface IMatchProbe : IDisposable
{
    MatchSample? Read(string game);
}
internal sealed record MatchProgress(string Game, DateTimeOffset Last, MatchSample[] Samples);
// Sigue una partida de principio a fin: mide cada 30 segundos y, al cerrar el juego, deja un resumen.
internal sealed class MatchWatch(IOptimizationStore store, Func<string?> game, Func<IMatchProbe> open, Func<DateTimeOffset>? clock = null, Func<BrakeFacts, BrakeFacts>? complete = null)
{
    internal const string ProgressKey = "match-progress", ReportKey = "match-last";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(28), Gap = TimeSpan.FromMinutes(10);
    private const int SaveEach = 10, Longest = 1500;
    private readonly List<MatchSample> samples = [];
    private IMatchProbe? probe;
    private string? current;
    private DateTimeOffset last;
    private int absent;
    private bool resumed;
    private DateTimeOffset Now => (clock ?? (() => DateTimeOffset.Now))();
    internal MatchReport? Tick()
    {
        var now = Now;
        if (!resumed)
        {
            // La app pudo cerrarse a mitad de la partida.
            resumed = true;
            if (store.Read<MatchProgress>(ProgressKey) is { } saved)
            {
                current = saved.Game;
                last = saved.Last;
                samples.AddRange(saved.Samples);
            }
        }
        var running = game();
        if (current is not null && (running != current || now - last > Gap))
        {
            // Dos ausencias seguidas: algunos juegos se reinician al arrancar.
            if (running is null && ++absent < 2)
                return null;
            return Finish();
        }
        absent = 0;
        if (running is null || current is not null && probe is not null && now - last < Every)
            return null;
        current = running;
        last = now;
        probe ??= open();
        if (probe.Read(running) is { } sample && samples.Count < Longest)
        {
            samples.Add(sample with { At = now });
            if (samples.Count % SaveEach == 0)
                Save();
        }
        return null;
    }
    // Al cerrar la app: lo medido no se pierde.
    internal void Pause()
    {
        if (current is not null && samples.Count > 0)
            Save();
        probe?.Dispose();
        probe = null;
    }
    private void Save() => store.Write(ProgressKey, new MatchProgress(current!, last, samples.ToArray()));
    private MatchReport? Finish()
    {
        var report = MatchReport.Build(GameList.Display(current!), samples, complete, BuildChannel.IsDevelopment);
        current = null;
        absent = 0;
        samples.Clear();
        probe?.Dispose();
        probe = null;
        store.Write<MatchProgress?>(ProgressKey, null);
        if (report is null)
            return null;
        store.Write(ReportKey, report);
        return report;
    }
}
internal static class MatchRuntime
{
    private const string ToldKey = "match-told";
    private static readonly object Sync = new();
    private static readonly MatchWatch Default = new(new LocalOptimizationStore(LocalDatabase.Default, true), GameList.Running, () => new MatchProbe(), null, facts =>
        BrakeCause.Read(facts.Gigahertz, CancellationToken.None) with { Plugged = facts.Plugged, Draining = facts.Draining });
    internal static MatchReport? Tick()
    {
        lock (Sync)
            return Default.Tick();
    }
    internal static void Pause()
    {
        // Si está midiendo en este momento no se espera: cerrar la ventana no debe tardar.
        if (!Monitor.TryEnter(Sync, 1500))
            return;
        try
        {
            Default.Pause();
        }
        finally { Monitor.Exit(Sync); }
    }
    internal static MatchReport? Last() => LocalDatabase.Default.Read<MatchReport>(MatchWatch.ReportKey);
    internal static MatchReport? Recent() => Last() is { } report && DateTimeOffset.Now - report.Ended < TimeSpan.FromDays(7) ? report : null;
    internal static MatchReport? Unseen() => Recent() is { Seen: false } report ? report : null;
    // Con lo que se acaba de saber (la prueba o el reinicio de energía), la causa se explica mejor.
    internal static MatchReport Explain(MatchReport report)
    {
        if (report.BrakedAt is not double speed || report.Problems.Length == 0)
            return report;
        var fresh = report with { Problems = [BrakeCause.Now(speed, CancellationToken.None) with { What = MatchReport.BrakeTitle(speed) }, .. report.Problems.Skip(1)] };
        LocalDatabase.Default.Write(MatchWatch.ReportKey, fresh);
        return fresh;
    }
    internal static void MarkSeen(bool seen = true)
    {
        if (Last() is { } report && report.Seen != seen)
            LocalDatabase.Default.Write(MatchWatch.ReportKey, report with { Seen = seen });
    }
    // Solo se avisa si algo lo frenó, y lo mismo una vez al día como máximo.
    internal static string? Notice(MatchReport report)
    {
        if (report.Problems.Length == 0)
            return null;
        var key = report.Problems[0].What.Split(':')[0];
        var told = LocalDatabase.Default.Read<HistoryItem>(ToldKey);
        if (told is not null && told.Subject == key && DateTimeOffset.Now - told.Date < TimeSpan.FromHours(20))
            return null;
        LocalDatabase.Default.Write(ToldKey, new HistoryItem(DateTimeOffset.Now, "Partida", key, ""));
        return report.Problems[0].What + ". Pulsa para ver por qué.";
    }
}
