using System.Diagnostics;
using System.Runtime.CompilerServices;
namespace ConfigMiPC.Modules;

// Mide cuánto tarda el procesador en hacer siempre el mismo cálculo. Menos tiempo es más rápido. No mide FPS.
internal static class SpeedProbe
{
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static uint Work()
    {
        uint x = 2463534242;
        for (int i = 0; i < 25_000_000; i++)
        {
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
        }
        return x;
    }
    internal static double Measure(CancellationToken token)
    {
        double best = double.MaxValue;
        uint keep = 0;
        for (int i = 0; i < 7; i++)
        {
            token.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            keep ^= Work();
            best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
        }
        GC.KeepAlive(keep);
        return best;
    }
    // Velocidad real aproximada: el cálculo encadena seis operaciones de un ciclo por vuelta.
    internal static double Gigahertz(double milliseconds) => milliseconds <= 0 ? 0 : 25_000_000d * 6 / milliseconds / 1_000_000;
    // Diferencias pequeñas son ruido de medición.
    internal static int Change(double before, double after)
    {
        if (before <= 0 || after <= 0)
            return 0;
        var percent = (before / after - 1) * 100;
        return Math.Abs(percent) < 5 ? 0 : (int)Math.Round(percent);
    }
}
