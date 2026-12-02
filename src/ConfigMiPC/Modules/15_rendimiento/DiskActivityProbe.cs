using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;
// Native PDH, English counter names work on localized Windows. No subprocess.
internal sealed class DiskActivityProbe : IDisposable
{
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source,IntPtr user,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,out uint type,out CounterValue value);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [StructLayout(LayoutKind.Explicit,Size=16)] private struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }
    private IntPtr query;
    private readonly List<IntPtr> counters=[];
    internal DiskActivityProbe()
    {
        if(PdhOpenQueryW(null,IntPtr.Zero,out query)!=0){query=IntPtr.Zero;return;}
        foreach(var drive in new[]{"C:","D:"})
            if(PdhAddEnglishCounterW(query,@"\LogicalDisk("+drive+@")\% Idle Time",IntPtr.Zero,out var counter)==0)counters.Add(counter);
        PdhCollectQueryData(query);
    }
    internal double? Sample()
    {
        if(query==IntPtr.Zero||counters.Count==0||PdhCollectQueryData(query)!=0)return null;
        double? max=null;
        foreach(var counter in counters)
        {
            if(PdhGetFormattedCounterValue(counter,0x200,out _,out var v)!=0||v.Status>1||!double.IsFinite(v.Value))return null;
            var busy=Math.Clamp(100-v.Value,0,100);
            max=max is double old?Math.Max(old,busy):busy;
        }
        return max;
    }
    public void Dispose(){if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;}}
}
