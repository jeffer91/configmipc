using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GamingReading(GameIdentity Game, DateTimeOffset Date, double? Cpu, double? Memory, double? Disk, string Phase, string[] Advice, bool Lightweight = false);
internal static class GamingReview
{
    internal static GamingReading[] History() => LocalDatabase.Default.Read<GamingReading[]>("gaming-review") ?? [];
    internal static string[] Recommend(double? cpu, double? memory, double? disk)
    {
        var advice = new List<string>();
        if (cpu >= 85)
            advice.Add("CPU elevada: revisa aplicaciones secundarias y considera prioridad superior a normal si es compatible.");
        if (memory >= 85)
            advice.Add("RAM elevada: considera cerrar aplicaciones autorizadas; guarda tu trabajo.");
        if (disk >= 80)
            advice.Add("Disco ocupado: aplaza copias, instalaciones y descargas.");
        if (cpu is null || memory is null || disk is null)
            advice.Add("Medición incompleta; no asumir que los recursos faltantes están libres.");
        if (advice.Count == 0)
            advice.Add("Sin presión global elevada en esta captura. No se justifica intensificar ajustes solo con estos datos.");
        advice.Add("No mide FPS, latencia de cuadros, GPU ni temperatura; no demuestra un cuello de botella del juego.");
        return advice.ToArray();
    }
    internal static string PersistentPressure(GamingReading[] history, GamingReading latest)
    {
        var samples = history.Where(x => x.Game == latest.Game && x.Phase == latest.Phase && x.Lightweight == latest.Lightweight && x.Date <= latest.Date && x.Date >= latest.Date.AddMinutes(-10)).OrderByDescending(x => x.Date).Take(3).ToArray();
        if (samples.Length < 3 || samples[0].Date - samples[^1].Date < TimeSpan.FromSeconds(15))
            return "Se requieren tres capturas comparables separadas en el tiempo para sugerir presión persistente.";
        var sustained = new List<string>();
        if (samples.All(x => x.Cpu >= 85))
            sustained.Add("CPU");
        if (samples.All(x => x.Memory >= 85))
            sustained.Add("RAM");
        if (samples.All(x => x.Disk >= 80))
            sustained.Add("disco");
        return sustained.Count == 0 ? "No se confirmó presión persistente en las tres capturas; no intensificar ajustes solo por estas mediciones." : "Presión repetida en " + string.Join(", ", sustained) + ". Revisa aplicaciones autorizadas y rendimiento real; no se aplicaron cambios.";
    }
    internal static bool SamplingAllowed(GamingAuthorization? session, bool lightweight) => session is not null && (!lightweight || session.AdaptiveReview);
    internal static async Task<string> Capture(CancellationToken token, bool lightweight = false)
    {
        var session = GamingSession.Current();
        if (session is null || !SamplingAllowed(session, lightweight) || GamingSession.Probe(session.Game) != GamingSession.IdentityStatus.Active)
            throw new IOException("Autoriza una sesión activa y, para el muestreo periódico, su diagnóstico ligero.");
        var phase = GamingTuning.Pending() is null ? "Sin ajuste registrado" : "Con ajuste registrado (puede ser parcial)";
        using var disk = lightweight ? null : new DiskActivityProbe();
        disk?.Sample();
        var cpu = await PerformanceService.Cpu(token, lightweight ? 250 : 1000);
        double? memory = PerformanceService.MemoryLoad();
        var activity = disk?.Sample();
        token.ThrowIfCancellationRequested();
        if (GamingSession.Probe(session.Game) != GamingSession.IdentityStatus.Active || GamingSession.Current() != session || lightweight && GamingSession.RecordingRunning())
            throw new IOException("La sesión cambió o comenzó OBS durante la medición; muestra descartada.");
        var history = History();
        var previous = history.FirstOrDefault(x => x.Game == session.Game && x.Lightweight == lightweight);
        var reading = new GamingReading(session.Game, DateTimeOffset.Now, cpu, memory, activity, phase, Recommend(cpu, memory, activity), lightweight);
        var updated = history.Prepend(reading).Take(60).ToArray();
        LocalDatabase.Default.Write("gaming-review", updated);
        string Format(double? v) => v is double x ? $"{x:N1}%" : "No disponible";
        string Delta(double? a, double? b) => a is double x && b is double y ? $"{y - x:+0.0;-0.0;0.0} pp" : "No disponible";
        return $"{phase}\nCPU: {Format(cpu)} · RAM: {Format(memory)} · Disco: {Format(activity)}\n" + string.Join("\n", reading.Advice) + "\n" + PersistentPressure(updated, reading) + (previous is null ? "" : $"\nComparación con captura anterior ({previous.Phase}): CPU {Delta(previous.Cpu, cpu)}, RAM {Delta(previous.Memory, memory)}, disco {Delta(previous.Disk, activity)}. Compara escenas equivalentes; no implica mejora de FPS.");
    }
}
