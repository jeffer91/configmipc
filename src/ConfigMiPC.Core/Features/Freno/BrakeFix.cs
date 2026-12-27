using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Una forma de quitar el freno que el procesador obedece desde fuera.
internal interface IBrakeWay : IDisposable
{
    string Name { get; }
    // Lo quita. Null si lo consiguió; si no, por qué no se pudo, en palabras sencillas.
    string? Release(CancellationToken token);
    // Lo vuelve a poner como estaba.
    void Restore();
    // Sin llamar a esto, al terminar no queda nada instalado.
    void Keep();
    bool Installed { get; }
}
internal sealed record BrakeTry(string Name, bool Works, double Gigahertz, string Why);
internal sealed record BrakeFixResult(DateTimeOffset Date, double Before, double After, BrakeTry[] Tries, string? Chosen, bool Installed = false, string? Warning = null);

// Prueba cada forma, mide con cada una y se queda con la más rápida. Si ninguna sirve, lo deja como estaba.
internal static class BrakeFix
{
    private const string Key = "brake-fix";
    internal static readonly TimeSpan RetryAge = TimeSpan.FromDays(7);

    internal static BrakeFixResult Run(IReadOnlyList<IBrakeWay> ways, Func<CpuSpeed> measure, Action<string> say, string? preferred = null, int settle = 2000, CancellationToken token = default)
    {
        var tries = new List<BrakeTry>();
        string? warning = null;
        void Restore(IBrakeWay way)
        {
            try { way.Restore(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { warning = "No pude volver a poner el freno como estaba. Al reiniciar la laptop vuelve solo."; }
        }
        bool Faster(CpuSpeed now, CpuSpeed old) => !now.Braked && now.Gigahertz > old.Gigahertz * 1.5;
        CpuSpeed Settled()
        {
            token.WaitHandle.WaitOne(settle);
            token.ThrowIfCancellationRequested();
            return measure();
        }
        try
        {
            say("Mido la velocidad de ahora");
            var before = measure();
            IBrakeWay? best = null;
            double top = 0;
            foreach (var way in ways.OrderByDescending(w => w.Name == preferred))
            {
                token.ThrowIfCancellationRequested();
                say("Pruebo con " + way.Name);
                string? why;
                try { why = way.Release(token); }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { why = ex.Message; }
                if (why is not null)
                {
                    tries.Add(new(way.Name, false, 0, why));
                    continue;
                }
                bool keep = false;
                try
                {
                    say("Mido la velocidad con " + way.Name);
                    var now = Settled();
                    bool works = Faster(now, before);
                    tries.Add(new(way.Name, works, now.Gigahertz, works ? $"Funciona: va a {now.Gigahertz:N1} GHz." : $"Quité el freno, pero sigue a {now.Gigahertz:N1} GHz."));
                    if (works && way.Name == preferred)
                    {
                        // Ya se sabía que esta es la mejor: no hace falta repetir todo.
                        keep = true;
                        way.Keep();
                        return new(DateTimeOffset.Now, before.Gigahertz, now.Gigahertz, [.. tries], way.Name, way.Installed);
                    }
                    // Un empate no cuenta: gana la primera.
                    if (works && now.Gigahertz > top * 1.05)
                        (best, top) = (way, now.Gigahertz);
                }
                finally
                {
                    if (!keep)
                        Restore(way);
                }
            }
            if (best is not null)
            {
                say("Me quedo con " + best.Name);
                bool done = false;
                try
                {
                    if (best.Release(token) is null && Settled() is var final && Faster(final, before))
                    {
                        done = true;
                        best.Keep();
                        return new(DateTimeOffset.Now, before.Gigahertz, final.Gigahertz, [.. tries], best.Name, best.Installed, warning);
                    }
                }
                finally
                {
                    if (!done)
                        Restore(best);
                }
            }
            say("Dejo todo como estaba");
            return new(DateTimeOffset.Now, before.Gigahertz, before.Gigahertz, [.. tries], null, false, warning);
        }
        finally
        {
            foreach (var way in ways)
            {
                try { way.Dispose(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { System.Diagnostics.Trace.WriteLine("Freno: " + ex.Message); }
            }
        }
    }
    internal static bool Intel => Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")?.Contains("GenuineIntel", StringComparison.Ordinal) == true;
    internal static BrakeFixResult? Last() => LocalDatabase.Default.Read<BrakeFixResult>(Key);
    internal static void Remember(BrakeFixResult? result) => LocalDatabase.Default.Write(Key, result);
    // Si funcionó, se ofrece siempre. Si no, otra vez a la semana: PawnIO puede haber cambiado.
    internal static bool Offer(BrakeFixResult? last, DateTimeOffset now) => last is null || last.Chosen is not null || now - last.Date > RetryAge;
}
