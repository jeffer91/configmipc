namespace ConfigMiPC.Modules;

// Un programa que gasta cada vez más memoria, sin bajar, durante al menos una hora.
internal sealed class MemoryWatch
{
    private const long GB = 1073741824;
    private readonly Dictionary<string, List<(DateTimeOffset At, long Bytes)>> series = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> told = new(StringComparer.OrdinalIgnoreCase);
    internal (string Process, long Bytes)? Observe(IReadOnlyDictionary<string, long> now, DateTimeOffset at)
    {
        foreach (var gone in series.Keys.Where(k => !now.ContainsKey(k)).ToArray())
            series.Remove(gone);
        (string, long)? found = null;
        foreach (var (name, bytes) in now.Where(n => n.Value >= GB / 2 || series.ContainsKey(n.Key)))
        {
            if (!series.TryGetValue(name, out var list))
                series[name] = list = [];
            list.Add((at, bytes));
            list.RemoveAll(x => at - x.At > TimeSpan.FromHours(2));
            var first = list[0];
            if (at - first.At < TimeSpan.FromMinutes(60) || list.Count < 6 || bytes - first.Bytes < 3 * GB / 2 || bytes < first.Bytes * 2)
                continue;
            var up = list.Zip(list.Skip(1), (a, b) => b.Bytes >= a.Bytes).Count(x => x);
            if (up < (list.Count - 1) * .8 || told.TryGetValue(name, out var last) && at - last < TimeSpan.FromHours(24))
                continue;
            told[name] = at;
            found ??= (name, bytes);
        }
        return found;
    }
}
