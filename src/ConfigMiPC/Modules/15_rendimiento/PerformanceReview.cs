using System.Diagnostics;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record PerformanceReading(DateTimeOffset Date,double? Cpu,double? Memory,double? Disk,string[] Findings,string[] Processes);
internal static class PerformanceReview
{
    internal static PerformanceReading[] History()=>LocalDatabase.Default.Read<PerformanceReading[]>("performance-review")??[];
    internal static async Task<PerformanceReading> Capture(CancellationToken token)
    {
        using var disk=new DiskActivityProbe();
        var cpus=new List<double>();var memories=new List<double>();var disks=new List<double>();
        for(int i=0;i<3;i++)
        {
            var cpu=await PerformanceService.Cpu(token,1000);
            if(cpu is double c)cpus.Add(c);
            if(PerformanceService.MemoryLoad() is uint m)memories.Add(m);
            if(disk.Sample() is double d)disks.Add(d);
        }
        var findings=new List<string>();
        void Evaluate(List<double> values,double threshold,string label,string advice)
        {
            if(values.Count!=3)findings.Add(label+": medición incompleta.");
            else if(values.All(v=>v>=threshold))findings.Add(label+": carga alta en tres muestras. "+advice);
            else findings.Add(label+": sin carga alta sostenida durante esta captura breve.");
        }
        Evaluate(cpus,85,"CPU","Revisa procesos activos en el Administrador de tareas.");
        Evaluate(memories,85,"RAM","Revisa aplicaciones con mayor memoria y guarda tu trabajo antes de cerrarlas.");
        Evaluate(disks,85,"Disco C/D","Revisa actividad de disco; aplaza copias o instalaciones si corresponde.");
        var processes=new List<(string Name,long Bytes)>();
        foreach(var p in Process.GetProcesses())
        {
            using(p){try{processes.Add((p.ProcessName,p.WorkingSet64));}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
        }
        token.ThrowIfCancellationRequested();
        var reading=new PerformanceReading(DateTimeOffset.Now,Mean(cpus),Mean(memories),Mean(disks),findings.ToArray(),processes.OrderByDescending(p=>p.Bytes).Take(8).Select(p=>$"{p.Name}: {p.Bytes/1048576d:N0} MB residentes").ToArray());
        LocalDatabase.Default.Write("performance-review",History().Prepend(reading).Take(60).ToArray());
        return reading;
    }
    private static double? Mean(List<double> values)=>values.Count==3?values.Average():null;
}
