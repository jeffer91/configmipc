using System.Diagnostics;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record PerformanceReading(DateTimeOffset Date,double? Cpu,double? Memory,double? Disk,string[] Findings,string[] Processes, string[]? CpuProcesses=null);
internal static class PerformanceReview
{
    internal static PerformanceReading[] History()=>LocalDatabase.Default.Read<PerformanceReading[]>("performance-review")??[];
    internal static async Task<PerformanceReading> Capture(CancellationToken token)
    {
        using var disk=new DiskActivityProbe();
        var start=ProcessTimes();
        var clock=Stopwatch.StartNew();
        var cpus=new List<double>();var memories=new List<double>();var disks=new List<double>();
        for(int i=0;i<3;i++)
        {
            var cpu=await PerformanceService.Cpu(token,1000);
            if(cpu is double c)cpus.Add(c);
            if(PerformanceService.MemoryLoad() is uint m)memories.Add(m);
            if(disk.Sample() is double d)disks.Add(d);
        }
        var end=ProcessTimes();
        var elapsed=clock.Elapsed.TotalSeconds;
        var cpuProcesses=end.Where(x=>start.TryGetValue(x.Key,out var old)&&x.Value.Seconds>=old.Seconds)
            .Select(x=>(x.Value.Name,Percent:100*(x.Value.Seconds-start[x.Key].Seconds)/Math.Max(0.001,elapsed)/Environment.ProcessorCount))
            .GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Select(g=>(Name:g.Key,Percent:g.Sum(x=>x.Percent),Count:g.Count()))
            .OrderByDescending(x=>x.Percent).Take(8).Select(x=>$"{x.Name} ({x.Count}): {Math.Clamp(x.Percent,0,100):N1}% CPU global aproximada").ToArray();
        var findings=new List<string>();
        void Evaluate(List<double> values,double threshold,string label,string advice)
        {
            if(values.Count!=3)findings.Add(label+": medición incompleta.");
            else if(values.All(v=>v>=threshold))findings.Add(label+": carga alta en tres muestras. "+advice);
            else if(values.Average()>=threshold)findings.Add(label+": promedio alto, pero no en todas las muestras. Repite en reposo. "+advice);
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
        var reading=new PerformanceReading(DateTimeOffset.Now,Mean(cpus),Mean(memories),Mean(disks),findings.ToArray(),processes.GroupBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).Select(g=>(Name:g.Key,Bytes:g.Sum(p=>p.Bytes),Count:g.Count())).OrderByDescending(p=>p.Bytes).Take(8).Select(p=>$"{p.Name} ({p.Count}): {p.Bytes/1048576d:N0} MB residentes (suma)").ToArray(),cpuProcesses);
        LocalDatabase.Default.Write("performance-review",History().Prepend(reading).Take(60).ToArray());
        return reading;
    }
    private static Dictionary<(int Id,long Start),(string Name,double Seconds)> ProcessTimes()
    {
        var result=new Dictionary<(int,long),(string,double)>();
        foreach(var p in Process.GetProcesses())
        {
            using(p){try{result[(p.Id,p.StartTime.ToUniversalTime().Ticks)]=(p.ProcessName,p.TotalProcessorTime.TotalSeconds);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}}
        }
        return result;
    }
    internal static string Compare(PerformanceReading before,PerformanceReading after)
    {
        string Delta(string label,double? a,double? b)=>a is double x&&b is double y?$"{label}: {x:N1}% a {y:N1}% ({y-x:+0.0;-0.0;0.0} puntos porcentuales)":label+": datos incompletos";
        return string.Join(Environment.NewLine,Delta("CPU",before.Cpu,after.Cpu),Delta("RAM",before.Memory,after.Memory),Delta("Disco C/D",before.Disk,after.Disk),"Variación observada; no demuestra causalidad. Compara cargas equivalentes.");
    }
    private static double? Mean(List<double> values)=>values.Count==3?values.Average():null;
}
