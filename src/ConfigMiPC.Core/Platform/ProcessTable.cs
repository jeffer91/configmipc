using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;

internal sealed record ProcessUse(string Name, double Percent);
// Consumo y ubicación de los programas según la tabla de Windows. No abre ningún proceso: tampoco el del juego.
internal static class ProcessTable
{
    private const int ProcessInformation = 5, ProcessIdInformation = 88;
    private const int BufferTooSmall = unchecked((int)0xC0000004);
    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, IntPtr buffer, int length, out int needed);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint QueryDosDeviceW(string device, [Out] char[] target, int length);

    internal static Dictionary<(long Id, long Start), (string Name, long Time, long Memory)> Times()
    {
        if (IntPtr.Size != 8)
            throw new PlatformNotSupportedException("Se necesita Windows de 64 bits.");
        int size = 1 << 20;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = NtQuerySystemInformation(ProcessInformation, buffer, size, out var needed);
                if (status == BufferTooSmall)
                {
                    size = Math.Max(size * 2, needed + 65536);
                    continue;
                }
                if (status != 0)
                    throw new IOException("Windows no dio la lista de programas.");
                var rows = new Dictionary<(long, long), (string, long, long)>();
                for (var row = buffer; ;)
                {
                    // SYSTEM_PROCESS_INFORMATION x64: memoria propia 8, inicio 32, usuario 40, núcleo 48, nombre 56, identificador 80.
                    var id = Marshal.ReadInt64(row, 80);
                    var length = (ushort)Marshal.ReadInt16(row, 56) / 2;
                    var text = Marshal.ReadIntPtr(row, 64);
                    if (id != 0)
                        rows[(id, Marshal.ReadInt64(row, 32))] = (text == IntPtr.Zero ? "System" : Path.GetFileNameWithoutExtension(Marshal.PtrToStringUni(text, length)),
                            Marshal.ReadInt64(row, 40) + Marshal.ReadInt64(row, 48), Marshal.ReadInt64(row, 8));
                    var next = Marshal.ReadInt32(row, 0);
                    if (next == 0)
                        return rows;
                    row += next;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        throw new IOException("Windows no dio la lista de programas.");
    }
    // Porcentaje de todo el procesador, sumando los procesos de cada programa.
    internal static ProcessUse[] Measure(CancellationToken token, int milliseconds = 2000)
    {
        var before = Times();
        var clock = Stopwatch.StartNew();
        token.WaitHandle.WaitOne(milliseconds);
        token.ThrowIfCancellationRequested();
        return Uses(before, Times(), clock.Elapsed);
    }
    internal static ProcessUse[] Uses(Dictionary<(long Id, long Start), (string Name, long Time, long Memory)> before, Dictionary<(long Id, long Start), (string Name, long Time, long Memory)> after, TimeSpan elapsed)
    {
        var all = elapsed.TotalMilliseconds * TimeSpan.TicksPerMillisecond * Environment.ProcessorCount;
        return after.Where(a => before.ContainsKey(a.Key)).GroupBy(a => a.Value.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ProcessUse(g.First().Value.Name, Math.Clamp(100 * g.Sum(a => Math.Max(0, a.Value.Time - before[a.Key].Time)) / all, 0, 100)))
            .OrderByDescending(u => u.Percent).ToArray();
    }
    // Memoria que ocupa cada programa, sumando sus procesos.
    internal static Dictionary<string, long> Memory() => Times().Values.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.Sum(t => t.Memory), StringComparer.OrdinalIgnoreCase);
    internal static string? PathOf(int id)
    {
        const int Chars = 32000;
        var text = Marshal.AllocHGlobal(Chars * 2);
        var request = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt64(request, 0, id);
            Marshal.WriteInt64(request, 8, 0);
            Marshal.WriteInt16(request, 10, unchecked((short)(Chars * 2)));
            Marshal.WriteIntPtr(request, 16, text);
            if (NtQuerySystemInformation(ProcessIdInformation, request, 24, out _) != 0)
                return null;
            return FromDevice(Marshal.PtrToStringUni(text, (ushort)Marshal.ReadInt16(request, 8) / 2));
        }
        finally { Marshal.FreeHGlobal(request); Marshal.FreeHGlobal(text); }
    }
    // Windows responde con el nombre interno del disco; se traduce a C:\, D:\…
    private static string? FromDevice(string path)
    {
        var target = new char[1024];
        foreach (var drive in DriveInfo.GetDrives())
        {
            var letter = drive.Name[..2];
            if (QueryDosDeviceW(letter, target, target.Length) == 0)
                continue;
            var device = new string(target, 0, Array.IndexOf(target, '\0'));
            if (path.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase))
                return letter + path[device.Length..];
        }
        return null;
    }
}
// Consumo de cada programa desde la lectura anterior, sin esperas.
internal sealed class ProcessMeter
{
    private Dictionary<(long Id, long Start), (string Name, long Time, long Memory)>? last;
    private readonly Stopwatch clock = new();
    internal ProcessUse[]? Read()
    {
        var now = ProcessTable.Times();
        var uses = last is null ? null : ProcessTable.Uses(last, now, clock.Elapsed);
        last = now;
        clock.Restart();
        return uses;
    }
}
