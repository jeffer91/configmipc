using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal enum Certainty { Sure, Likely, Unknown }
// Lo único que se ofrece para seguir: quitar el freno, los pasos del reinicio de energía, la prueba guiada o la pantalla de juegos.
internal enum NextStep { None, Release, PowerReset, CpuTest, Games }
// Qué falló, por qué y qué hacer. Siempre dice cuánta seguridad hay.
internal sealed record Diagnosis(string What, Certainty Certainty, string Why, string Fix, NextStep Next = NextStep.None)
{
    internal string WhyText => Certainty switch
    {
        Certainty.Sure => "Por qué: " + Why,
        Certainty.Likely => "Por qué (probable): " + Why,
        _ => ("Por qué: aún no lo sé. " + Why).Trim()
    };
}
// Resultado de la prueba con y sin cargador, para no pedirla cada vez.
internal sealed record CpuTrial(DateTimeOffset Date, bool PluggedBraked, bool BatteryBraked);
internal sealed record BrakeFacts(double Gigahertz, bool? Plugged, uint? WindowsPercent = null, uint? WindowsMegahertz = null, bool Firmware = false, bool Draining = false,
    double? BatteryHealth = null, CpuTrial? Trial = null, bool ResetDone = false, bool Offer = false, bool Tried = false);

// Por qué está frenado el procesador. Explain decide con lo medido; Read junta las pruebas. No cambia nada.
internal static class BrakeCause
{
    private const string TrialKey = "cpu-trial", ResetKey = "power-reset-done";
    internal static readonly TimeSpan TrialAge = TimeSpan.FromDays(30);

    internal static Diagnosis Explain(BrakeFacts facts)
    {
        var found = Cause(facts);
        // Si es Windows quien lo limita, eso se arregla en Windows. Con batería no hace falta forzar nada.
        if (found.Certainty == Certainty.Sure || facts.Plugged == false)
            return found;
        if (facts.Offer)
            return found with { Fix = "Pruebo dos formas de quitar el freno y me quedo con la que funcione.", Next = NextStep.Release };
        return facts.Tried ? found with { Fix = "Ya probé a quitar el freno y no se pudo. " + found.Fix } : found;
    }
    private static Diagnosis Cause(BrakeFacts facts)
    {
        var what = $"El procesador va a {facts.Gigahertz:N1} GHz";
        // Un tope de Windows solo explica un freno tan grande si es muy bajo.
        if (facts.WindowsPercent is >= 1 and <= 60 and var percent)
            return new(what, Certainty.Sure, $"Windows le tiene puesto un tope del {percent} %.",
                facts.Plugged == false ? "Enchufa el cargador: ese tope es para cuando usas la batería." : "Marca «El procesador tiene un límite puesto» y pulsa Optimizar. Si no sale, cierra el juego y pulsa Analizar.");
        if (facts.WindowsMegahertz is >= 1 and <= 1500 and var limit)
            return new(what, Certainty.Sure, $"Windows le tiene puesto un tope de {limit / 1000d:N1} GHz.", "Elige el plan Equilibrado en las opciones de energía de Windows.");
        var worn = facts.BatteryHealth is < .5 and var health ? $" Además, la batería está gastada: guarda el {health * 100:N0} % de lo que guardaba nueva." : "";
        var windows = facts.WindowsPercent == 100 ? " Windows no le puso ningún tope." : "";
        // La prueba solo cuenta si coincide con lo que pasa ahora.
        var trial = facts.Trial is { } t && (facts.Plugged != false ? t.PluggedBraked : t.BatteryBraked) ? facts.Trial : null;
        if (trial is { PluggedBraked: true, BatteryBraked: true })
            return new(what, Certainty.Likely, "Pasa con y sin cargador: puede ser la batería o un sensor de la laptop." + worn,
                facts.ResetDone ? "Ya probaste el reinicio de energía. Llévala a un técnico." : "Haz una vez el reinicio de energía.", facts.ResetDone ? NextStep.None : NextStep.PowerReset);
        if (facts.Plugged == false)
            return trial is not null ? new(what, Certainty.Likely, "Solo pasa con batería." + worn, "Usa el cargador para jugar. Si te molesta sin él, pide que revisen la batería.")
                : new(what, worn.Length > 0 ? Certainty.Likely : Certainty.Unknown, worn.Length > 0 ? worn.Replace(" Además, la", "La") : "Falta ver si con cargador también pasa.", "Haz la prueba: dura un par de minutos.", NextStep.CpuTest);
        if (facts.Draining)
            return new(what, Certainty.Likely, "No llega suficiente energía: la batería baja aunque está enchufado." + worn,
                facts.ResetDone ? "Mira los vatios (W) del cargador: deben ser los que pide tu laptop. Conéctalo directo a la pared."
                    : "Haz una vez el reinicio de energía. Si sigue igual, revisa los vatios (W) del cargador.", facts.ResetDone ? NextStep.None : NextStep.PowerReset);
        if (trial is not null)
            return new(what, Certainty.Likely, "La laptop lo frena solo al enchufarla." + windows + worn,
                facts.ResetDone ? "Ya probaste el reinicio. Mira los vatios (W) del cargador y prueba otro original. Si sigue igual, puede ser el conector: llévala a un técnico."
                    : "Haz una vez el reinicio de energía. Si sigue igual, revisa los vatios (W) del cargador.", facts.ResetDone ? NextStep.None : NextStep.PowerReset);
        return facts.Firmware ? new(what, Certainty.Likely, "Windows registró que la propia laptop lo limita." + worn, "Haz la prueba para saber si tiene que ver con el cargador.", NextStep.CpuTest)
            : new(what, Certainty.Unknown, (windows + worn).Trim(), "Haz la prueba y lo sabremos.", NextStep.CpuTest);
    }
    internal static BrakeFacts Read(double gigahertz, CancellationToken token)
    {
        var plugged = WindowsPowerPlatform.Instance.OnAcPower();
        var limits = PowerLimitReview.Current();
        // Lo que pasó jugando también cuenta: ahí es cuando más energía hace falta.
        var match = MatchRuntime.Last();
        var draining = plugged != false && (BatteryState.Read() is { Draining: true } || match is { Draining: true } && DateTimeOffset.Now - match.Ended < TimeSpan.FromDays(1));
        var fix = BrakeFix.Last();
        return new(gigahertz, plugged, plugged == false ? limits?.Dc : limits?.Ac, plugged == false ? limits?.FrequencyDc : limits?.FrequencyAc,
            FirmwareLimits(token), draining, BatteryState.Health(token), Trial(), ResetDone(),
            BrakeFix.Intel && BrakeFix.Offer(fix, DateTimeOffset.Now), fix is { Chosen: null });
    }
    internal static Diagnosis Now(double gigahertz, CancellationToken token) => Explain(Read(gigahertz, token));

    internal static void Remember(CpuSpeed plugged, CpuSpeed battery)
    {
        LocalDatabase.Default.Write(TrialKey, new CpuTrial(DateTimeOffset.Now, plugged.Braked, battery.Braked));
        if (!plugged.Braked && !battery.Braked)
            Fixed();
    }
    internal static CpuTrial? Trial(LocalDatabase? database = null)
    {
        var db = database ?? LocalDatabase.Default;
        var trial = db.Read<CpuTrial>(TrialKey);
        // Pruebas hechas antes de que la app las recordara.
        if (trial is null && db.Events<HistoryItem>().Where(e => e.Subject == "Prueba del procesador").MaxBy(e => e.Date) is { } old)
            trial = old.State.StartsWith("Es el cargador", StringComparison.Ordinal) ? new(old.Date, true, false)
                : old.State.StartsWith("No es el cargador", StringComparison.Ordinal) ? new(old.Date, true, true) : null;
        return trial is not null && DateTimeOffset.Now - trial.Date < TrialAge ? trial : null;
    }
    internal static bool ResetDone() => LocalDatabase.Default.Read<bool>(ResetKey);
    internal static void MarkReset() => LocalDatabase.Default.Write(ResetKey, true);
    // Va bien enchufado: lo anterior ya no sirve para explicar nada.
    internal static void Fixed()
    {
        if (Trial() is null or { PluggedBraked: false } && !ResetDone())
            return;
        LocalDatabase.Default.Write(ResetKey, false);
        LocalDatabase.Default.Write(TrialKey, new CpuTrial(DateTimeOffset.Now, false, false));
    }
    // Aviso 37 de Windows: el firmware de la laptop mantiene lento el procesador.
    private static bool FirmwareLimits(CancellationToken token)
    {
        try
        {
            return Task.Run(() => WindowsQuery.Run("wevtutil.exe", ["qe", "System",
                "/q:*[System[Provider[@Name='Microsoft-Windows-Kernel-Processor-Power'] and (EventID=37) and TimeCreated[timediff(@SystemTime) <= 172800000]]]", "/f:xml", "/c:1", "/rd:true"], token, 10), token)
                .GetAwaiter().GetResult().Contains("<EventID", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is System.IO.IOException or TimeoutException or System.ComponentModel.Win32Exception) { return false; }
    }
}
