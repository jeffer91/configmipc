using System.Diagnostics;
namespace ConfigMiPC.Modules;
internal static class UpdateActivityGate
{
    internal static async Task<string?> Reason(CancellationToken token)
    {
        if(GamingSession.KnownGameOrRecordingRunning())return "Juego conocido u OBS activo.";
        if(PerformanceService.LowBattery())return "Batería baja.";
        var cpu=await PerformanceService.Cpu(token,500);
        var memory=PerformanceService.MemoryLoad();
        if(cpu is null||memory is null)return "Carga del equipo sin confirmar.";
        if(cpu>=75||memory>=85)return "Carga elevada de CPU o memoria.";
        using var disk=new DiskActivityProbe();
        await Task.Delay(500,token);
        if(disk.Sample() is double activity&&activity>=80)return "Actividad elevada de disco.";
        return GamingSession.KnownGameOrRecordingRunning()?"Juego conocido u OBS iniciado durante la comprobación.":null;
    }
}
