using System.Diagnostics;
using System.Globalization;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum GraphicsUse { Unknown, Fast, Slow }
internal sealed record GraphicsHeat(double? Celsius, bool Slowed);
// Qué gráfica usa el juego y si está frenada por calor. Solo lectura.
internal static class GameGraphics
{
    // SW y HW thermal slowdown de NVML.
    private const ulong Thermal = 0x20 | 0x40;
    internal static (string Name, int Id)? RunningGame()
    {
        if (GameList.Running() is not { } name)
            return null;
        var all = Process.GetProcessesByName(name);
        try
        {
            return all.Length == 0 ? null : (name, all[0].Id);
        }
        finally
        {
            foreach (var p in all)
                p.Dispose();
        }
    }
    internal static (bool Two, GraphicsUse Use) Read(int id, CancellationToken token)
    {
        using var probe = new GpuEngineProbe();
        if (!probe.TwoVendors)
            return (false, GraphicsUse.Unknown);
        token.WaitHandle.WaitOne(1000);
        token.ThrowIfCancellationRequested();
        return (true, Decide(probe.Read(id)));
    }
    // En una laptop la gráfica básica siempre hace algo, porque lleva la imagen a la pantalla: solo se afirma lo que está claro.
    internal static GraphicsUse Decide((double? Basic, double? Nvidia) use) => use.Nvidia >= 5 && use.Nvidia >= (use.Basic ?? 0) ? GraphicsUse.Fast :
        use.Basic >= 25 && (use.Nvidia ?? 0) < 2 ? GraphicsUse.Slow : GraphicsUse.Unknown;
    internal static GraphicsHeat? Heat(CancellationToken token)
    {
        var tool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!File.Exists(tool))
            return null;
        // El campo cambió de nombre en los controladores nuevos.
        foreach (var field in new[] { "clocks_event_reasons.active", "clocks_throttle_reasons.active" })
            try
            {
                var raw = Task.Run(() => WindowsQuery.Run(tool, ["--query-gpu=temperature.gpu," + field, "--format=csv,noheader,nounits"], token, 5), token).GetAwaiter().GetResult();
                if (Parse(raw) is { } heat)
                    return heat;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception) { }
        return null;
    }
    internal static GraphicsHeat? Parse(string raw)
    {
        var cells = raw.Split('\n')[0].Split(',', StringSplitOptions.TrimEntries);
        if (cells.Length != 2 || !double.TryParse(cells[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var celsius) || celsius is < 1 or > 130)
            return null;
        return cells[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(cells[1][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var reasons)
            ? new(celsius, (reasons & Thermal) != 0) : null;
    }
}
