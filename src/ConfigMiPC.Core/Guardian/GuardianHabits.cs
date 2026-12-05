namespace ConfigMiPC.Modules;

internal sealed record HabitSample(DateTimeOffset Date, bool? LowLoad, bool Quiet);
internal static class GuardianHabits
{
    internal static HabitSample[] Observe(HabitSample[] history, DateTimeOffset now, bool quiet, double? cpu, uint? memory, double? disk)
    {
        var slot = now.ToUnixTimeSeconds() / 1800;
        bool? low = quiet ? false : cpu.HasValue && memory.HasValue && disk.HasValue ? cpu < 50 && memory < 80 && disk < 50 : null;
        var existing = history.FirstOrDefault(x => x.Date.ToUnixTimeSeconds() / 1800 == slot);
        if (existing is not null)
        {
            // A later busy observation overrides an optimistic sample. Missing telemetry
            // does not erase earlier observations. At most one record per half hour.
            if (existing.LowLoad == false || low is null || existing.LowLoad == low)
                return history;
            if (existing.LowLoad == true && low != false)
                return history;
        }
        return history.Where(x => x.Date <= now && x.Date > now.AddDays(-28) && x.Date.ToUnixTimeSeconds() / 1800 != slot).Prepend(new HabitSample(now, low, quiet)).Take(1344).ToArray();
    }
    internal static string Suggest(HabitSample[] history, DateTimeOffset now)
    {
        var candidates = history.Where(x => x.Date <= now && x.Date > now.AddDays(-28) && x.LowLoad.HasValue)
            .GroupBy(x => x.Date.LocalDateTime.Hour)
            .Select(g => new { Hour = g.Key, Days = g.Select(x => x.Date.LocalDateTime.Date).Distinct().Count(), Count = g.Count(), Low = g.Count(x => x.LowLoad == true) })
            .Where(g => g.Days >= 3 && g.Count >= 4 && g.Low * 100 >= g.Count * 75)
            .OrderByDescending(g => (double)g.Low / g.Count).ThenByDescending(g => g.Count).Take(3).ToArray();
        return candidates.Length == 0 ? "Aún no hay suficientes observaciones para sugerir horarios." : string.Join(Environment.NewLine, candidates.Select(g => $"{g.Hour:00}:00–{g.Hour:00}:59 · {g.Low}/{g.Count} muestras de carga baja, {g.Days} días observados. Horario orientativo, no garantía."));
    }
}
