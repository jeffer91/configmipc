using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;
// Native PDH, English counter names work on localized Windows. No subprocess.
internal sealed class DiskActivityProbe : IDisposable
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct CounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }
    private IntPtr query;
    private readonly Dictionary<string, IntPtr> counters = [];
    internal DiskActivityProbe()
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0)
        {
            query = IntPtr.Zero;
            return;
        }
        void Add(string name, string path)
        {
            if (PdhAddEnglishCounterW(query, path, IntPtr.Zero, out var counter) == 0)
                counters[name] = counter;
        }
        foreach (var drive in new[] { "C:", "D:" })
        {
            Add(drive, @"\LogicalDisk(" + drive + @")\% Idle Time");
            Add(drive + " latency", @"\LogicalDisk(" + drive + @")\Avg. Disk sec/Transfer");
            Add(drive + " bytes", @"\LogicalDisk(" + drive + @")\Disk Bytes/sec");
            Add(drive + " read", @"\LogicalDisk(" + drive + @")\Disk Read Bytes/sec");
            Add(drive + " write", @"\LogicalDisk(" + drive + @")\Disk Write Bytes/sec");
        }
        Add("CPU MHz", @"\Processor Information(_Total)\Processor Frequency");
        Add("CPU performance", @"\Processor Information(_Total)\% Processor Performance");
        Add("CPU load", @"\Processor Information(_Total)\% Processor Time");
        PdhCollectQueryData(query);
    }
    internal Dictionary<string, double> Read()
    {
        var result = new Dictionary<string, double>();
        if (query == IntPtr.Zero || counters.Count == 0 || PdhCollectQueryData(query) != 0)
            return result;
        foreach (var (name, counter) in counters)
        {
            if (PdhGetFormattedCounterValue(counter, 0x8200, out _, out var v) != 0 || v.Status > 1 || !double.IsFinite(v.Value) || v.Value < 0)
                continue;
            result[name] = name is "C:" or "D:" ? Math.Clamp(100 - v.Value, 0, 100) : name.EndsWith(" latency") ? v.Value * 1000 : v.Value;
        }
        return result;
    }
    internal double? Sample()
    {
        var r = Read();
        var values = r.Where(x => x.Key is "C:" or "D:").Select(x => x.Value).ToArray();
        return values.Length == 0 ? null : values.Max();
    }
    public void Dispose()
    {
        if (query != IntPtr.Zero)
        {
            PdhCloseQuery(query);
            query = IntPtr.Zero;
        }
    }
}
