using System.IO;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record GamingReading(GameIdentity Game,DateTimeOffset Date,double? Cpu,double? Memory,double? Disk,string Phase,string[] Advice);
internal static class GamingReview
{
    internal static GamingReading[] History()=>LocalDatabase.Default.Read<GamingReading[]>("gaming-review")??[];
    internal static string[] Recommend(double? cpu,double? memory,double? disk)
    {
        var advice=new List<string>();
        if(cpu>=85)advice.Add("CPU elevada: revisa aplicaciones secundarias y considera prioridad superior a normal si es compatible.");
        if(memory>=85)advice.Add("RAM elevada: considera cerrar aplicaciones autorizadas; guarda tu trabajo.");
        if(disk>=80)advice.Add("Disco ocupado: aplaza copias, instalaciones y descargas.");
        if(cpu is null||memory is null||disk is null)advice.Add("Medición incompleta; no asumir que los recursos faltantes están libres.");
        if(advice.Count==0)advice.Add("Sin presión global elevada en esta captura. No se justifica intensificar ajustes solo con estos datos.");
        advice.Add("No mide FPS, latencia de cuadros, GPU ni temperatura; no demuestra un cuello de botella del juego.");
        return advice.ToArray();
    }
    internal static async Task<string> Capture(CancellationToken token)
    {
        var session=GamingSession.Current();
        if(session is null||!GamingSession.Active())throw new IOException("Autoriza una sesión activa.");
        var phase=GamingTuning.Pending() is null?"Sin ajuste registrado":"Con ajuste registrado (puede ser parcial)";
        using var disk=new DiskActivityProbe();
        disk.Sample();
        var cpu=await PerformanceService.Cpu(token,1000);
        double? memory=PerformanceService.MemoryLoad();
        var activity=disk.Sample();
        token.ThrowIfCancellationRequested();
        if(!GamingSession.Active()||GamingSession.Current()!=session)throw new IOException("La sesión cambió durante la medición.");
        var previous=History().FirstOrDefault(x=>x.Game==session.Game);
        var reading=new GamingReading(session.Game,DateTimeOffset.Now,cpu,memory,activity,phase,Recommend(cpu,memory,activity));
        LocalDatabase.Default.Write("gaming-review",History().Prepend(reading).Take(60).ToArray());
        string Format(double? v)=>v is double x?$"{x:N1}%":"No disponible";
        string Delta(double? a,double? b)=>a is double x&&b is double y?$"{y-x:+0.0;-0.0;0.0} pp":"No disponible";
        return $"{phase}\nCPU: {Format(cpu)} · RAM: {Format(memory)} · Disco: {Format(activity)}\n"+string.Join("\n",reading.Advice)+(previous is null?"":$"\nComparación con captura anterior ({previous.Phase}): CPU {Delta(previous.Cpu,cpu)}, RAM {Delta(previous.Memory,memory)}, disco {Delta(previous.Disk,activity)}. Compara escenas equivalentes; no implica mejora de FPS.");
    }
}
