using System.Diagnostics;
namespace ConfigMiPC.Modules;

internal static class UpdateActivityGate
{
    internal static async Task<string?> Reason(CancellationToken token)
    {
        if (GamingSession.KnownGameOrRecordingRunning())
            return "Juego conocido u OBS activo.";
        if (PerformanceService.LowBattery())
            return "Batería baja.";
        var cpu = await PerformanceService.Cpu(token, 500);
        var memory = PerformanceService.MemoryLoad();
        if (cpu is null || memory is null)
            return "Carga del equipo sin confirmar.";
        if (cpu >= 75 || memory >= 85)
            return "Carga elevada de CPU o memoria.";
        using var disk = new DiskActivityProbe();
        var samples = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            await Task.Delay(1000, token);
            if (disk.Sample() is double activity)
                samples.Add(activity);
        }
        if (samples.Count == 3 && samples.All(x => x >= 80))
            return "Actividad elevada de disco sostenida durante tres muestras.";
        return GamingSession.KnownGameOrRecordingRunning() ? "Juego conocido u OBS iniciado durante la comprobación." : null;
    }
}
