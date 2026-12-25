namespace ConfigMiPC.Modules;

internal sealed record SlowBaseline(double Cpu = 30, double Memory = 50, int Samples = 0);

// Aprende el uso normal de este equipo y avisa solo si algo se mantiene muy por encima durante varios minutos.
internal sealed class SlowWatch(SlowBaseline baseline)
{
    internal const int Needed = 20;
    private int cpuHigh, memoryHigh;
    internal SlowBaseline Baseline { get; private set; } = baseline;
    internal string? Observe(double? cpu, double? memory)
    {
        if (cpu is not double c || memory is not double m)
            return null;
        cpuHigh = c >= Math.Max(85, Baseline.Cpu + 20) ? cpuHigh + 1 : 0;
        memoryHigh = m >= Math.Max(88, Math.Min(94, Baseline.Memory + 8)) ? memoryHigh + 1 : 0;
        // Los picos no cambian lo que se considera normal.
        if (cpuHigh == 0 && memoryHigh == 0)
        {
            var weight = Baseline.Samples < 50 ? .1 : .01;
            Baseline = new(Baseline.Cpu + (c - Baseline.Cpu) * weight, Baseline.Memory + (m - Baseline.Memory) * weight, Math.Min(1_000_000, Baseline.Samples + 1));
        }
        if (memoryHigh >= Needed)
        {
            memoryHigh = cpuHigh = 0;
            return "La memoria lleva varios minutos casi llena. Cierra lo que no estés usando.";
        }
        if (cpuHigh >= Needed)
        {
            cpuHigh = 0;
            return "El procesador lleva varios minutos al máximo.";
        }
        return null;
    }
}

internal sealed record NoticeLog(DateTimeOffset? Last = null, DateTimeOffset? LastUrgent = null);
internal static class NoticePolicy
{
    // Un aviso normal al día como máximo; uno urgente puede salir aparte, también una vez al día.
    internal static bool Allows(NoticeLog log, DateTimeOffset now, bool urgent) => urgent
        ? log.LastUrgent is not { } u || now - u >= TimeSpan.FromHours(24)
        : (log.Last is not { } l || now - l >= TimeSpan.FromHours(24)) && (log.LastUrgent is not { } v || now - v >= TimeSpan.FromHours(24));
    internal static NoticeLog Mark(NoticeLog log, DateTimeOffset now, bool urgent) => urgent ? log with { LastUrgent = now } : log with { Last = now };
}
