namespace ConfigMiPC.Modules;

internal sealed record GuardianModeReading(string Mode, double Seconds, double CpuSeconds, long PeakBytes, int Samples)
{
    public double? AverageCpu => Seconds > 0 ? 100 * CpuSeconds / Seconds : null;
    public double PeakMB => PeakBytes / 1048576d;
}
internal static class GuardianTelemetry
{
    internal static GuardianModeReading[] Add(GuardianModeReading[] rows, string mode, TimeSpan cpu, TimeSpan wall, int cores, long ram)
    {
        if (mode is not ("Reposo" or "Trabajo normal" or "Gaming" or "Multimedia/pausa" or "Mixto/no confirmado") || wall <= TimeSpan.Zero || cpu < TimeSpan.Zero || cores < 1 || ram < 0)
            return rows;
        var old = rows.FirstOrDefault(x => x.Mode == mode) ?? new(mode, 0, 0, 0, 0);
        return rows.Where(x => x.Mode != mode).Append(old with
        {
            Seconds = old.Seconds + wall.TotalSeconds,
            CpuSeconds = old.CpuSeconds + cpu.TotalSeconds / cores,
            PeakBytes = Math.Max(old.PeakBytes, ram),
            Samples = old.Samples + 1
        }).ToArray();
    }
    internal static double? Cpu(TimeSpan cpu, TimeSpan wall, int cores)
    {
        if (wall <= TimeSpan.Zero || cpu < TimeSpan.Zero || cores < 1)
            return null;
        return Math.Clamp(100 * cpu.TotalMilliseconds / wall.TotalMilliseconds / cores, 0, 100);
    }
}
