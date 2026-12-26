using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Si la batería sube o baja y a qué ritmo, en vatios. Solo lectura y sin administrador.
internal sealed record BatteryState(bool Plugged, double? Watts)
{
    // Por debajo de 2 W puede ser solo el ajuste normal de la carga.
    internal bool Draining => Plugged && Watts <= -2;
    [StructLayout(LayoutKind.Sequential)]
    private struct Native
    {
        internal byte AcOnLine, Present, Charging, Discharging, Spare1, Spare2, Spare3, Tag;
        internal uint MaxCapacity, Remaining;
        internal int Rate;
        internal uint EstimatedTime, Alert1, Alert2;
    }
    [DllImport("powrprof.dll")] private static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out Native output, uint outputSize);
    internal static BatteryState? Read()
    {
        try
        {
            return CallNtPowerInformation(5, IntPtr.Zero, 0, out var state, (uint)Marshal.SizeOf<Native>()) == 0 && state.Present != 0
                ? new(state.AcOnLine != 0, FromRate(state.Rate)) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }
    // Windows usa el valor mínimo cuando no lo sabe.
    internal static double? FromRate(int rate) => rate == int.MinValue || Math.Abs((long)rate) > 500_000 ? null : rate / 1000d;
    // Cuánto guarda hoy frente a cuando era nueva, según el informe de batería de Windows.
    internal static double? Health(CancellationToken token)
    {
        var file = Path.Combine(Path.GetTempPath(), $"configmipc-bateria-{Guid.NewGuid():N}.xml");
        try
        {
            Task.Run(() => WindowsQuery.Run("powercfg.exe", ["/batteryreport", "/xml", "/output", file], token, 10), token).GetAwaiter().GetResult();
            return File.Exists(file) ? ParseHealth(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or Win32Exception or UnauthorizedAccessException) { return null; }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    internal static double? ParseHealth(string xml)
    {
        static double Value(string text, string name) => Regex.Match(text, $@"<{name}>\s*(\d+)\s*</{name}>") is { Success: true } m && double.TryParse(m.Groups[1].Value, out var n) ? n : 0;
        double design = Value(xml, "DesignCapacity"), full = Value(xml, "FullChargeCapacity");
        return design > 0 && full > 0 && full <= design * 1.5 ? Math.Min(1, full / design) : null;
    }
}
