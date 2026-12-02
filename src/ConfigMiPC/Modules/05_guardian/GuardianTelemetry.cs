namespace ConfigMiPC.Modules;
internal static class GuardianTelemetry
{
    internal static double? Cpu(TimeSpan cpu,TimeSpan wall,int cores)
    {
        if(wall<=TimeSpan.Zero||cpu<TimeSpan.Zero||cores<1)return null;
        return Math.Clamp(100*cpu.TotalMilliseconds/wall.TotalMilliseconds/cores,0,100);
    }
}
