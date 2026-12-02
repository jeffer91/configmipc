using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record PackageRow(string Name,string Id,string Source,string Version);
internal static class PackageCenter
{
    internal static string Source(string source)=>source is "winget" or "msstore"?source:throw new ArgumentException("Origen no permitido.");
    internal static string Key(string source,string id)=>Source(source)+":"+ProgramService.ValidateId(id).ToUpperInvariant();
    internal static bool Success(string output)=>output.StartsWith("Código: 0\n",StringComparison.Ordinal);
    internal static bool Absent(string output)=>output.StartsWith("Código: -1978335212\n",StringComparison.Ordinal);
    // WinGet emits human-readable tables. Truncated or ambiguous rows are never executable.
    internal static PackageRow[] Parse(string output,string source)
    {
        Source(source);
        if(!Success(output))return [];
        var rows=new List<PackageRow>();bool table=false;
        foreach(var raw in output.Split('\n'))
        {
            var line=raw.Trim().Trim('\r');
            if(line.Length>=5&&line.All(c=>c=='-')){table=true;continue;}
            if(!table)continue;
            var cols=Regex.Split(line,@"\s{2,}");
            if(cols.Length<3||cols[1].Contains('…')||cols[1].Contains("...")||!Regex.IsMatch(cols[1],@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z"))continue;
            if(source=="msstore"&&!Regex.IsMatch(cols[1],@"\A[A-Z0-9]{12,14}\z",RegexOptions.IgnoreCase))continue;
            if(source=="winget"&&!cols[1].Contains('.'))continue;
            if((cols[^1] is "winget" or "msstore")&&cols[^1]!=source)continue;
            rows.Add(new(cols[0],cols[1],source,cols[2]));
        }
        return rows.DistinctBy(r=>Key(r.Source,r.Id)).ToArray();
    }
    private static Task<string> Read(string source,CancellationToken token,params string[] args)=>ProgramService.ReadCommand([..args,"--source",Source(source),"--accept-source-agreements","--disable-interactivity"],token);
    internal static Task<string> Search(string query,string source,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(query)||query.Length>200||query.StartsWith("-"))throw new ArgumentException("Introduce un nombre válido.");
        return Read(source,token,"search","--query",query,"--count","50");
    }
    internal static Task<string> List(string source,bool upgrades,CancellationToken token)=>upgrades?Read(source,token,"list","--upgrade-available"):Read(source,token,"list");
    internal static Task<string> Exact(ProgramEntry p,CancellationToken token)=>Read(p.Source,token,"list","--id",ProgramService.ValidateId(p.Id!),"--exact");
    internal static Task<string> Show(ProgramEntry p,CancellationToken token)=>Read(p.Source,token,"show","--id",ProgramService.ValidateId(p.Id!),"--exact");
    internal static ProgramService.Presence Detect(string output,ProgramEntry p)=>ProgramService.InterpretList(output,p.Id!);
    internal static string[] Arguments(ProgramEntry p,bool upgrade,string? folder)
    {
        var args=new List<string>{upgrade?"upgrade":"install","--id",ProgramService.ValidateId(p.Id!),"--exact","--source",Source(p.Source),"--accept-source-agreements","--interactive"};
        if(!upgrade){args.Add("--no-upgrade");if(p.Source=="winget"&&folder is not null){args.Add("--location");args.Add(folder);}}
        return args.ToArray();
    }
    internal static async Task<string> Execute(ProgramEntry p,bool upgrade,string? folder)
    {
        if(!upgrade&&p.Source=="winget")
        {
            var expected=ProgramService.ProposedFolder(p.Id!);
            if(!string.Equals(expected,folder,StringComparison.OrdinalIgnoreCase))throw new IOException("Cambió el destino.");
            var target=PreferredPaths.Target();PreferredPaths.EnsureSafeDirectory(Path.GetDirectoryName(expected)!,target);
            if(Directory.Exists(expected))PreferredPaths.CheckDirectory(expected);
            if(File.Exists(expected))throw new IOException("Destino ocupado por un archivo.");
        }
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe");
        if(!File.Exists(path))throw new IOException("WinGet no disponible.");
        var psi=new ProcessStartInfo(path){UseShellExecute=false};
        foreach(var a in Arguments(p,upgrade,folder))psi.ArgumentList.Add(a);
        using var process=Process.Start(psi)??throw new IOException("No se pudo iniciar WinGet.");
        await process.WaitForExitAsync();
        if(process.ExitCode!=0)throw new IOException("WinGet terminó con código "+process.ExitCode+". Revisa la ventana del instalador.");
        return "WinGet terminó con código 0";
    }
    internal static string Location(ProgramEntry p,CancellationToken token)
    {
        // ARP names are hints, not proof of the location of every component.
        var matches=GuardianInventory.Read(token).Where(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrWhiteSpace(x.Location)).Select(x=>x.Location).Distinct().ToArray();
        return matches.Length==1?"Ubicación declarada: "+matches[0]:"Ubicación no confirmada";
    }
    internal static async Task<string> StoreVolume(CancellationToken token,string? setRoot=null)
    {
        var script="$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; ";
        if(setRoot is not null)
        {
            var target=PreferredPaths.Target();
            if(!string.Equals(target.Root,setRoot,StringComparison.OrdinalIgnoreCase)||!Regex.IsMatch(setRoot,@"\A[A-Za-z]:\\\z"))throw new IOException("Unidad preferida inválida.");
            var volume=MigrationNative.VolumeId(target.Root);
            // Existing registered package volumes only; Windows Settings creates a missing volume.
            script+="$v=Get-AppxVolume | Where-Object { $_.PackageStorePath -and $_.PackageStorePath.StartsWith('"+setRoot+"',[StringComparison]::OrdinalIgnoreCase) -and -not $_.IsOffline }; if (@($v).Count -ne 1) { throw 'Configura primero la unidad en Almacenamiento de Windows' }; Set-AppxDefaultVolume -Volume $v; ";
            if(MigrationNative.VolumeId(target.Root)!=volume)throw new IOException("Cambió la unidad.");
        }
        script+="(Get-AppxDefaultVolume).PackageStorePath";
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in new[]{"-NoProfile","-NonInteractive","-EncodedCommand",Convert.ToBase64String(Encoding.Unicode.GetBytes(script))})psi.ArgumentList.Add(a);
        using var p=Process.Start(psi)??throw new IOException("No se pudo consultar Appx.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        try{await p.WaitForExitAsync(timeout.Token);var value=(await stdout.WaitAsync(timeout.Token)).Trim();var error=await stderr.WaitAsync(timeout.Token);if(p.ExitCode!=0||!Path.IsPathFullyQualified(value))throw new IOException("Volumen Store no confirmado: "+error);return value;}
        catch(OperationCanceledException){try{if(!p.HasExited)p.Kill(true);}catch{}if(token.IsCancellationRequested)throw;throw new TimeoutException("La consulta Appx excedió 20 segundos; revisa Almacenamiento de Windows.");}
    }
}
