using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record NvidiaReading(double? Celsius, bool Hot, bool Power, double? Use, double? UsedMB, double? TotalMB);
// Mide el equipo durante la partida. No abre el juego ni cambia nada, y cada lectura que falla queda vacía.
internal sealed class MatchProbe : IMatchProbe
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    // Freno por calor (0x20 y 0x40) y por falta de energía (0x80). El tope normal de potencia (0x4) no es un problema.
    private const ulong Thermal = 0x20 | 0x40, PowerBrake = 0x80;
    private static readonly string[] ReasonFields = ["clocks_event_reasons.active", "clocks_throttle_reasons.active"];
    private readonly DiskActivityProbe counters = new();
    private readonly ProcessMeter programs = new();
    private int reads, checks, reasonField, failures;
    private bool confirmed, noNvidia;
    private GraphicsUse graphics;

    private static T? Try<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) { Trace.WriteLine("Partida: " + ex.Message); return default; }
    }
    public MatchSample? Read(string game)
    {
        // Los contadores dan el promedio desde la lectura anterior: la primera solo prepara.
        var uses = Try(programs.Read);
        var values = Try(counters.Read) ?? [];
        if (reads++ == 0)
            return null;
        double? Value(string name) => values.TryGetValue(name, out var value) ? value : null;
        var running = Try(() => GameGraphics.RunningGame() is { } found ? (int?)found.Id : null);
        // Qué gráfica usa no cambia a cada rato y mirarlo cuesta más: al principio y después de vez en cuando.
        if (running is int id && (reads is 3 or 6 || reads % 20 == 0) && graphics != GraphicsUse.Fast)
            graphics = Try(() => GameGraphics.Read(id, CancellationToken.None)).Use;
        double? performance = Value("CPU performance"), load = Value("CPU load"), sure = null;
        // El cálculo cronometrado confirma el freno: pocas veces, para no quitarle fuerza al juego.
        if (!confirmed && checks < 3 && MatchReport.Slow(performance, load))
        {
            checks++;
            if (Try(() => CpuTest.Measure(CancellationToken.None)) is { Braked: true } slow)
            {
                confirmed = true;
                sure = slow.Gigahertz;
            }
        }
        var gpu = Try(Nvidia);
        var disk = new[] { "C:", "D:" }.Where(d => values.ContainsKey(d)).OrderByDescending(d => values[d]).FirstOrDefault();
        var names = GameList.Names();
        var top = uses?.FirstOrDefault(u => u.Name != "ConfigMiPC" && !GamingApplications.AntiCheat(u.Name) && !names.Contains(u.Name, StringComparer.OrdinalIgnoreCase));
        var battery = Try(BatteryState.Read);
        var (ping, lost) = Connection();
        return new(DateTimeOffset.Now, running is not null && Front() == running, performance, Value("CPU MHz"), load, sure, graphics, gpu?.Use, gpu?.Celsius, gpu?.Hot == true, gpu?.Power == true,
            gpu?.UsedMB, gpu?.TotalMB, PerformanceService.MemoryLoad(), battery?.Plugged ?? WindowsPowerPlatform.Instance.OnAcPower(), battery?.Watts, top?.Name, top?.Percent ?? 0,
            disk, disk is null ? null : values[disk], disk is null ? null : Value(disk + " latency"), ping, lost);
    }
    // Solo pregunta a Windows qué ventana está delante.
    private static int? Front() => GetForegroundWindow() is var window && window != IntPtr.Zero && GetWindowThreadProcessId(window, out var id) != 0 ? id : null;
    private NvidiaReading? Nvidia()
    {
        var tool = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (noNvidia || !File.Exists(tool))
            return null;
        // El campo cambió de nombre en los controladores nuevos: se recuerda el que funciona.
        for (int attempt = 0; attempt < ReasonFields.Length; attempt++)
            try
            {
                return ParseNvidia(WindowsQuery.Run(tool, [$"--query-gpu=temperature.gpu,{ReasonFields[reasonField]},utilization.gpu,memory.used,memory.total", "--format=csv,noheader,nounits"],
                    CancellationToken.None, 5).GetAwaiter().GetResult());
            }
            catch (TimeoutException) { return null; }
            catch (IOException) { reasonField = 1 - reasonField; }
        noNvidia = ++failures >= 3;
        return null;
    }
    internal static NvidiaReading? ParseNvidia(string raw)
    {
        var cells = raw.Split('\n')[0].Split(',', StringSplitOptions.TrimEntries);
        if (cells.Length != 5)
            return null;
        double? Number(int index, double max) => double.TryParse(cells[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n >= 0 && n <= max ? n : null;
        var reasons = cells[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(cells[1][2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits) ? bits : 0;
        return new(Number(0, 130), (reasons & Thermal) != 0, (reasons & PowerBrake) != 0, Number(2, 100), Number(3, 1e6), Number(4, 1e6));
    }
    // Tres preguntas cortas a un servidor público. Mide la conexión, no los servidores del juego.
    private static (double? Milliseconds, bool? Lost) Connection()
    {
        try
        {
            using var ping = new Ping();
            var times = new List<long>();
            for (int i = 0; i < 3; i++)
                if (ping.Send("1.1.1.1", 1000) is { Status: IPStatus.Success } reply)
                    times.Add(reply.RoundtripTime);
            times.Sort();
            return (times.Count == 0 ? null : times[times.Count / 2], times.Count < 2);
        }
        catch (PingException) { return (null, true); }
        catch (Exception ex) { Trace.WriteLine("Partida, conexión: " + ex.Message); return (null, null); }
    }
    public void Dispose() => counters.Dispose();
}
