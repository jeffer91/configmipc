namespace ConfigMiPC.Modules;

internal sealed record CpuSpeed(double Gigahertz, bool Braked);
// Velocidad real del procesador y prueba con y sin cargador. Solo mide.
internal static class CpuTest
{
    internal static CpuSpeed Measure(CancellationToken token)
    {
        using var speed = new DiskActivityProbe();
        // La propia prueba lo pone a trabajar: así se ve aunque el PC esté tranquilo.
        var real = SpeedProbe.Gigahertz(SpeedProbe.Measure(token));
        var read = speed.Read();
        // Dos medidas distintas antes de afirmarlo: lo que informa Windows y un cálculo cronometrado.
        return read.TryGetValue("CPU performance", out var rate) && read.TryGetValue("CPU MHz", out var mhz) && OneClick.Braked(rate, real)
            ? new(rate * mhz / 100000, true) : new(real, false);
    }
    internal static (string Title, string Detail) Verdict(CpuSpeed plugged, CpuSpeed battery) => (plugged.Braked, battery.Braked) switch
    {
        (true, false) => ("Es el cargador o su conexión", $"Con cargador va a {plugged.Gigahertz:N1} GHz y sin él va bien. Prueba con el cargador original de tu laptop y mira que tenga los vatios (W) que pide."),
        (true, true) => ("No es el cargador", $"Va a {battery.Gigahertz:N1} GHz con y sin cargador. Apaga la laptop, desenchúfala y mantén pulsado el botón de encendido 15 segundos. Si sigue igual, puede ser la batería o un sensor: llévala a un técnico."),
        (false, true) => ("Solo va lento con batería", "Con el cargador puesto va bien. Juega siempre enchufado; si con batería te molesta, pide que revisen la batería."),
        _ => ("Ahora va bien", "El procesador trabaja a buena velocidad con y sin cargador.")
    };
}
