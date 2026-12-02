using System.Diagnostics;
namespace ConfigMiPC.Modules;
internal static class UpdateActivityGate
{
    internal static async Task<string?> Reason(CancellationToken token)
    {
        foreach(var name in new[]{"FC26","FC26Trial","PokeMMO","obs64","obs32"})
        {
            var processes=Process.GetProcessesByName(name);
            try{if(processes.Length>0)return "Juego o grabación detectados: "+name;}
            finally{foreach(var p in processes)p.Dispose();}
        }
        if(PerformanceService.LowBattery())return "Batería baja.";
        var cpu=await PerformanceService.Cpu(token,500);
        var memory=PerformanceService.MemoryLoad();
        if(cpu is null||memory is null)return "Carga del equipo sin confirmar.";
        if(cpu>=75||memory>=85)return "Carga elevada de CPU o memoria.";
        using var disk=new DiskActivityProbe();
        await Task.Delay(500,token);
        if(disk.Sample() is double activity&&activity>=80)return "Actividad elevada de disco.";
        return null;
    }
}
