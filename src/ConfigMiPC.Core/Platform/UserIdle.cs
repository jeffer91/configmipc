using System.Runtime.InteropServices;
namespace ConfigMiPC.Modules;

// Cuánto hace que nadie toca el teclado ni el ratón.
internal static class UserIdle
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        internal uint Size, Time;
    }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInput info);
    internal static TimeSpan Time()
    {
        var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
    }
}
