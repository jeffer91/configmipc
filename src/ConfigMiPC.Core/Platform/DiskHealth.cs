using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;

using Microsoft.Win32.SafeHandles;
namespace ConfigMiPC.Modules;

// Errores de lectura que Windows registró en el último mes y a qué disco pertenecen. Solo lectura.
internal static class DiskHealth
{
    private const uint GetDeviceNumber = 0x2D1080;
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceNumber
    {
        internal int Type, Number, Partition;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr input, int inputSize, out DeviceNumber output, int outputSize, out int returned, IntPtr overlapped);
    private static readonly object Sync = new();
    private static (DateTimeOffset At, int[] Disks)? cached;

    // Windows cuida los SSD él solo salvo que alguien lo haya apagado.
    internal static bool CareOff()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem");
        return key?.GetValue("DisableDeleteNotification") is int value && value != 0;
    }
    internal static int? NumberOf(string root)
    {
        // Sin pedir lectura ni escritura: basta para preguntar el número y no necesita administrador.
        using var volume = CreateFileW(@"\\.\" + root[..2], 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        return !volume.IsInvalid && DeviceIoControl(volume, GetDeviceNumber, IntPtr.Zero, 0, out var number, Marshal.SizeOf<DeviceNumber>(), out _, IntPtr.Zero) ? number.Number : null;
    }
    internal static int[] Parse(string xml) => Regex.Matches(xml, @"\\Device\\Harddisk(\d+)\\", RegexOptions.IgnoreCase).Select(m => int.Parse(m.Groups[1].Value)).ToArray();
    internal static int Errors(string root, CancellationToken token)
    {
        lock (Sync)
        {
            if (cached is not { } known || DateTimeOffset.Now - known.At > TimeSpan.FromMinutes(10))
            {
                try
                {
                    var xml = Task.Run(() => WindowsQuery.Run("wevtutil.exe", ["qe", "System",
                        "/q:*[System[Provider[@Name='disk'] and (EventID=7) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]", "/f:xml", "/c:200", "/rd:true"], token, 10), token)
                        .GetAwaiter().GetResult();
                    known = (DateTimeOffset.Now, Parse(xml));
                }
                catch (Exception ex) when (ex is IOException or TimeoutException or Win32Exception)
                {
                    System.Diagnostics.Trace.WriteLine("Errores de disco: " + ex.Message);
                    return 0;
                }
                cached = known;
            }
            return NumberOf(root) is int number ? known.Disks.Count(d => d == number) : 0;
        }
    }
}
