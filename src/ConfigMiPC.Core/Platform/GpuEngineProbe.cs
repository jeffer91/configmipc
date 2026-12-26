using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace ConfigMiPC.Modules;

// Windows PDH GPU Engine wildcard. Busiest engine per adapter, not sum of all engines.
// DXGI LUID maps PDH instances to vendor; if mapping/counter fails leave unavailable.
internal sealed class GpuEngineProbe : IDisposable
{
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, ref uint count, IntPtr buffer);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAdapter(IntPtr self, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDescription(IntPtr self, out AdapterDesc desc);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideo, DedicatedSystem, SharedSystem;
        public uint LuidLow; public int LuidHigh; public uint Flags;
    }
    private static T Method<T>(IntPtr obj, int slot) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));
    private readonly Dictionary<string, uint> vendors = new(StringComparer.OrdinalIgnoreCase);
    private IntPtr query, counter;
    internal GpuEngineProbe()
    {
        try
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
            if (CreateDXGIFactory1(ref iid, out var factory) >= 0 && factory != IntPtr.Zero)
            {
                try
                {
                    var next = Method<EnumAdapter>(factory, 12);
                    for (uint i = 0; i < 32; i++)
                    {
                        if (next(factory, i, out var adapter) < 0 || adapter == IntPtr.Zero)
                            break;
                        try
                        {
                            if (Method<GetDescription>(adapter, 10)(adapter, out var desc) >= 0 && (desc.Flags & 2) == 0)
                                vendors[$"luid_0x{unchecked((uint)desc.LuidHigh):x8}_0x{desc.LuidLow:x8}"] = desc.VendorId;
                        }
                        finally { Marshal.Release(adapter); }
                    }
                }
                finally { Marshal.Release(factory); }
            }
            if (vendors.Count == 0)
                return;
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0)
            {
                query = IntPtr.Zero;
                return;
            }
            if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter) != 0)
            {
                Dispose();
                return;
            }
            PdhCollectQueryData(query);
        }
        catch { Dispose(); }
    }
    private static readonly Regex EngineName = new(@"(luid_0x[0-9a-f]+_0x[0-9a-f]+)_phys_(\d+)_eng_(\d+)_engtype_([^#]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static (double? Intel, double? Nvidia) Aggregate(IEnumerable<(string Name, double Value)> rows, IReadOnlyDictionary<string, uint> vendorMap)
    {
        var engines = new Dictionary<(string Luid, string Engine), double>();
        foreach (var row in rows)
        {
            if (!double.IsFinite(row.Value) || row.Value < 0 || row.Value > 100)
                continue;
            var m = EngineName.Match(row.Name);
            if (!m.Success)
                continue;
            var raw = m.Groups[1].Value.ToLowerInvariant().Split('_');
            if (raw.Length != 3 || !uint.TryParse(raw[1][2..], System.Globalization.NumberStyles.HexNumber, null, out var hi) || !uint.TryParse(raw[2][2..], System.Globalization.NumberStyles.HexNumber, null, out var lo))
                continue;
            var luid = $"luid_0x{hi:x8}_0x{lo:x8}";
            if (!vendorMap.ContainsKey(luid))
                continue;
            var key = (luid, m.Groups[2].Value + "_" + m.Groups[3].Value);
            engines[key] = engines.GetValueOrDefault(key) + row.Value;
        }
        double? Vendor(uint vendor)
        {
            var values = engines.Where(x => vendorMap[x.Key.Luid] == vendor).Select(x => Math.Clamp(x.Value, 0, 100)).ToArray();
            return values.Length > 0 ? values.Max() : null;
        }
        return (Vendor(0x8086), Vendor(0x10de));
    }
    // Laptop con gráfica básica (Intel o AMD) y NVIDIA.
    internal bool TwoVendors => vendors.ContainsValue(0x10de) && vendors.Values.Any(v => v is 0x8086 or 0x1002);
    internal (double? Intel, double? Nvidia) Read(int? process = null)
    {
        if (query == IntPtr.Zero || counter == IntPtr.Zero)
            return (null, null);
        IntPtr buffer = IntPtr.Zero;
        try
        {
            if (PdhCollectQueryData(query) != 0)
                return (null, null);
            uint bytes = 0, count = 0;
            var rc = PdhGetFormattedCounterArrayW(counter, 0x8200, ref bytes, ref count, IntPtr.Zero);
            if (rc != 0x800007D2 || bytes == 0 || bytes > 4 * 1024 * 1024)
                return (null, null);
            uint allocated = bytes;
            buffer = Marshal.AllocHGlobal((int)allocated);
            if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref bytes, ref count, buffer) != 0 || count > 10000 || count * 24UL > allocated)
                return (null, null);
            var rows = new List<(string, double)>();
            // x64 PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, DWORD status, aligned double.
            if (IntPtr.Size != 8)
                return (null, null);
            for (int i = 0; i < count; i++)
            {
                var item = IntPtr.Add(buffer, i * 24);
                var status = Marshal.ReadInt32(item, 8);
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                if (status is 0 or 1 && name is not null)
                    rows.Add((name, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
            if (process is not int id)
                return Aggregate(rows, vendors);
            // Solo el programa pedido; una gráfica básica AMD cuenta igual que una Intel.
            return Aggregate(rows.Where(r => r.Item1.StartsWith($"pid_{id}_", StringComparison.OrdinalIgnoreCase)),
                vendors.ToDictionary(v => v.Key, v => v.Value == 0x1002 ? 0x8086 : v.Value, StringComparer.OrdinalIgnoreCase));
        }
        catch { return (null, null); }
        finally { if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); }
    }
    public void Dispose()
    {
        if (query != IntPtr.Zero)
        {
            PdhCloseQuery(query);
            query = IntPtr.Zero;
        }
        counter = IntPtr.Zero;
    }
}
