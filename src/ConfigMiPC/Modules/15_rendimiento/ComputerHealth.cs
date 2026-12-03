using System.IO;
using System.Text.Json;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record HealthTile(string Name,string Value,string State,string Detail,double? Percent=null);
internal sealed record HealthSnapshot(DateTimeOffset Date,HealthTile[] Tiles,string[] CpuProcesses,string[] MemoryProcesses,string[] Findings,string[] Details,LimitSnapshot? Limits=null);
internal static class ComputerHealth
{
    internal const string Normal="Normal",Review="Revisar",High="Carga alta",Critical="Alerta",Unknown="Sin datos";
    internal static HealthSnapshot? Last()=>LocalDatabase.Default.Read<HealthSnapshot>("computer-health");
    internal static HealthTile LoadTile(string name,double? value,string detail)
    {
        if(value is not double p||!double.IsFinite(p)||p<0||p>100)return new(name,"Sin medición",Unknown,detail);
        return new(name,$"{p:N1} %",p>=85?High:p>=70?Review:Normal,detail,p);
    }
    internal static string SpaceState(long free,long total)=>total<=0?Unknown:SystemStorageReview.Level(free,total) switch
    {"CRÍTICO"=>Critical,"ALERTA"=>Critical,"PRECAUCIÓN"=>Review,_=>Normal};
    internal static async Task<HealthSnapshot> Capture(CancellationToken token,IProgress<(int Done,int Total,string Stage)>? progress=null)
    {
        var tiles=new List<HealthTile>();var findings=new List<string>();var details=new List<string>();
        void Guard(){token.ThrowIfCancellationRequested();if(GamingSession.KnownGameOrRecordingRunning())throw new OperationCanceledException("Análisis aplazado por juego conocido u OBS.");}
        void Stage(int n,string name){Guard();progress?.Report((n,6,name));}
        Stage(0,"CPU, RAM, actividad de disco y procesos (3 muestras)");
        var perf=await PerformanceReview.Capture(token);
        tiles.Add(LoadTile("Procesador",perf.Cpu,"Promedio de tres muestras de 1 segundo. "+Safe(NativeHardware.Cpu)));
        tiles.Add(LoadTile("Memoria RAM",perf.Memory,"Promedio de tres muestras. "+Safe(NativeHardware.Memory)));
        tiles.Add(LoadTile("Actividad de discos C/D",perf.Disk,"Promedio de actividad del disco más ocupado en cada muestra; no mide salud física."));
        findings.AddRange(perf.Findings);
        Stage(1,"Capacidad, hardware y alimentación");
        var volumes=VolumeService.Read();
        foreach(var v in volumes.Take(8))
        {
            tiles.Add(new("Espacio "+v.Root,$"{v.FreeGB:N1} GB libres",SpaceState(v.FreeBytes,v.TotalBytes),$"{v.UsedPercent:N1}% ocupado de {v.TotalGB:N1} GB; {v.Format}",v.UsedPercent));
        }
        if(volumes.Count==0)tiles.Add(new("Almacenamiento","No disponible",Unknown,"No se pudieron enumerar unidades fijas."));
        details.Add(Safe(NativeHardware.Computer));details.Add(Safe(NativeHardware.Windows));details.Add(Safe(NativeHardware.Graphics));
        var battery=Safe(NativeHardware.Battery);
        tiles.Add(new("Alimentación",PerformanceService.LowBattery()?"Batería baja":"Consultar detalle",PerformanceService.LowBattery()?Review:Unknown,battery));
        Stage(2,"GPU, salud de discos y sensores");
        // Providers have independent result flags; an empty or failed query never becomes healthy.
        var providers=await ReadProviders(token);
        Guard();
        var gpu=providers.FirstOrDefault(x=>x.Name=="gpu");
        var gpuMax=gpu is {Ok:true,Rows.Length:>0}?gpu.Rows.Select(x=>Number(x,"Usage")).Where(x=>x.HasValue).Max():null;
        tiles.Add(LoadTile("GPU · motor más activo",gpuMax,"Instantánea del motor más ocupado, no uso total de GPU. "+Safe(NativeHardware.Graphics)));
        var physical=providers.FirstOrDefault(x=>x.Name=="disks");
        if(physical is {Ok:true,Rows.Length:>0})
        {
            foreach(var row in physical.Rows.Take(8))
            {
                var health=Str(row,"Health");var operational=Str(row,"Operational");
                var state=health.Equals("Unhealthy",StringComparison.OrdinalIgnoreCase)?Critical:health.Equals("Warning",StringComparison.OrdinalIgnoreCase)?Review:
                    health.Equals("Healthy",StringComparison.OrdinalIgnoreCase)&&operational.Equals("OK",StringComparison.OrdinalIgnoreCase)?Normal:Unknown;
                var label=Str(row,"Name");tiles.Add(new("Salud física · "+label,health,state,"Estado comunicado por Windows: "+operational+". No sustituye pruebas SMART completas."));
            }
        }
        else tiles.Add(new("Salud física de discos","No disponible",Unknown,"Windows no devolvió un estado verificable."));
        var thermal=providers.FirstOrDefault(x=>x.Name=="thermal");
        if(thermal is {Ok:true,Rows.Length:>0})
        {
            var values=thermal.Rows.Select(x=>Number(x,"Celsius")).Where(x=>x.HasValue&&x.Value>=-20&&x.Value<=150).Select(x=>x!.Value).ToArray();
            tiles.Add(values.Length==0?new("Temperaturas","No disponible",Unknown,"Sensores sin lectura válida."):new("Temperaturas ACPI",$"{values.Max():N1} °C",Unknown,"Zona ACPI más caliente, no necesariamente CPU/GPU. Sin límite térmico específico del fabricante."));
            foreach(var row in thermal.Rows.Take(8))details.Add("Zona térmica: "+Str(row,"Name")+" · "+Str(row,"Celsius")+" °C");
        }
        else tiles.Add(new("Temperaturas","No disponible",Unknown,"Sensores ACPI no expuestos; no se infiere temperatura de CPU/GPU."));
        Stage(3,"Dispositivos y eventos recientes de Windows");
        var devices=providers.FirstOrDefault(x=>x.Name=="devices");
        var deviceCount=CountRows(devices);
        tiles.Add(new("Dispositivos",deviceCount is int dc?$"{dc} problemas registrados":"No disponible",deviceCount is null?Unknown:deviceCount>0?Review:Normal,"Códigos de problema no nulos de dispositivos presentes; revisar controladores antes de cambiar."));
        if(devices is {Ok:true})foreach(var row in devices.Rows.Take(12))details.Add("Dispositivo: "+Str(row,"Name")+" · código "+Str(row,"Code"));
        var events=providers.FirstOrDefault(x=>x.Name=="events");
        var eventCount=CountRows(events);
        tiles.Add(new("Eventos del sistema",eventCount is int ec?(ec>=50?"50+":ec.ToString())+" eventos":"No disponible",eventCount is null?Unknown:eventCount>0?Review:Normal,"Errores críticos o de error seleccionados de almacenamiento y hardware (últimos 7 días; máximo 50). No demuestra una avería actual."));
        if(events is {Ok:true})foreach(var row in events.Rows.Take(20))details.Add("Evento: "+Str(row,"Date")+" · "+Str(row,"Provider")+" · ID "+Str(row,"Id"));
        foreach(var t in tiles.Where(t=>t.State is Critical or Review or High))findings.Add(t.Name+": "+t.Value+" · "+t.State+". "+t.Detail);
        foreach(var p in providers.Where(x=>!x.Ok))details.Add(p.Name+": consulta no disponible.");
        Stage(4,"Comprobando restricciones de configuración");
        var limits=await HardwareLimits.Capture(token);
        Stage(5,"Guardando resultado local");
        var result=new HealthSnapshot(DateTimeOffset.Now,tiles.ToArray(),perf.CpuProcesses??[],perf.Processes,findings.Distinct().ToArray(),details.ToArray(),limits);
        LocalDatabase.Default.Write("computer-health",result);
        progress?.Report((6,6,"Análisis general completado"));
        return result;
    }
    private static string Safe(Func<string> read){try{return read();}catch{return "No disponible";}}
    private sealed record Provider(string Name,bool Ok,JsonElement[] Rows);
    private static int? CountRows(Provider? p)=>p is {Ok:true}?p.Rows.Length:null;
    private static string Str(JsonElement x,string key)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(key,out var v)&&v.ValueKind!=JsonValueKind.Null?v.ToString():"No disponible";
    private static double? Number(JsonElement x,string key)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var d)&&double.IsFinite(d)?d:null;
    private static async Task<Provider[]> ReadProviders(CancellationToken token)
    {
        try
        {
            var raw=await WindowsQuery.ReadPowerShell("""
function Check($name,[scriptblock]$query) {
 try { $rows=@(& $query); [pscustomobject]@{Name=$name;Ok=$true;Rows=$rows} }
 catch { [pscustomobject]@{Name=$name;Ok=$false;Rows=@()} }
}
$result=@(
 (Check 'gpu' { Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop | Sort-Object UtilizationPercentage -Descending | Select-Object -First 8 @{n='Usage';e={[double]$_.UtilizationPercentage}} })
 (Check 'disks' { Get-PhysicalDisk -ErrorAction Stop | Select-Object -First 8 @{n='Name';e={$_.FriendlyName}},@{n='Health';e={[string]$_.HealthStatus}},@{n='Operational';e={$_.OperationalStatus -join ', '}} })
 (Check 'thermal' { Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop | Where-Object {$_.CurrentTemperature -gt 0} | Select-Object -First 8 @{n='Name';e={$_.InstanceName}},@{n='Celsius';e={[math]::Round($_.CurrentTemperature/10.0-273.15,1)}} })
 (Check 'devices' { Get-PnpDevice -PresentOnly -ErrorAction Stop | Where-Object {$_.Problem -and [string]$_.Problem -ne 'CM_PROB_NONE'} | Select-Object -First 100 @{n='Name';e={$_.FriendlyName}},@{n='Code';e={[string]$_.Problem}} })
 (Check 'events' {
   $filter=@{LogName='System';StartTime=(Get-Date).AddDays(-7);Level=1,2;ProviderName=@('disk','Ntfs','Microsoft-Windows-Ntfs','Microsoft-Windows-WHEA-Logger','stornvme','storahci','Microsoft-Windows-StorPort')}
   try { Get-WinEvent -FilterHashtable $filter -MaxEvents 50 -ErrorAction Stop | Select-Object @{n='Date';e={$_.TimeCreated.ToString('s')}},@{n='Provider';e={$_.ProviderName}},Id }
   catch { if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw} }
 })
)
ConvertTo-Json -InputObject $result -Depth 5 -Compress
""",token,40);
            return JsonSerializer.Deserialize<Provider[]>(raw.Trim())??[];
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex) when(ex is IOException or TimeoutException or JsonException or System.ComponentModel.Win32Exception){return [];}
    }
}
