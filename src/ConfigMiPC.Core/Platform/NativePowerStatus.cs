using System.Runtime.InteropServices;
namespace ConfigMiPC.Core;

internal enum PowerLineState : byte
{
    Offline = 0,
    Online = 1,
    Unknown = 255
}

// Read-only native equivalent of the WinForms PowerStatus properties used by RC14.
// Keep the legacy per-property refresh and percent conversion in this refactor.
internal static class NativePowerStatus
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static SystemPowerStatus Read()
    {
        // Like the original WinForms property access, read the returned struct.
        // Do not introduce a different policy for failed reads in B1.2.
        _ = GetSystemPowerStatus(out var status);
        return status;
    }

    internal static PowerLineState DecodeLine(byte value) => (PowerLineState)value;

    // Preserve RC14/WinForms behavior: values above 100 (including 255)
    // are clamped to 1. A future change to missing-data policy is separate.
    internal static float DecodePercent(byte value) => Math.Min(value / 100f, 1f);

    internal static PowerLineState PowerLineStatus => DecodeLine(Read().ACLineStatus);

    internal static float BatteryLifePercent => DecodePercent(Read().BatteryLifePercent);
}
