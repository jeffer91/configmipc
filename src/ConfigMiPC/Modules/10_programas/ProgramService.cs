using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record ProgramEntry(string Name,string? Id,string Url,string Method);
internal static class ProgramService
{
    internal static readonly ProgramEntry[] Catalog=[
        new("EA Sports FC 26",null,"https://www.ea.com/games/ea-sports-fc/fc-26","Instalación guiada; verificar plataforma y licencia"),
        new("EA App","ElectronicArts.EADesktop","https://www.ea.com/ea-app","WinGet; biblioteca de juegos guiada"),
        new("Word web gratuito",null,"https://word.cloud.microsoft/","Web"),
        new("Excel web gratuito",null,"https://excel.cloud.microsoft/","Web"),
        new("Foxit PDF Reader","Foxit.FoxitReader","https://www.foxit.com/pdf-reader/","WinGet"),
        new("Claude",null,"https://claude.ai/","Web"),
        new("ChatGPT",null,"https://chatgpt.com/","Web"),
        new("Visual Studio Code","Microsoft.VisualStudioCode","https://code.visualstudio.com/","WinGet"),
        new("Brave","Brave.Brave","https://brave.com/download/","WinGet"),
        new("Git","Git.Git","https://git-scm.com/downloads","WinGet"),
        new("Node.js LTS","OpenJS.NodeJS.LTS","https://nodejs.org/","WinGet"),
        new("FFmpeg","Gyan.FFmpeg","https://ffmpeg.org/download.html","WinGet"),
        new("OBS Studio","OBSProject.OBSStudio","https://obsproject.com/","WinGet"),
        new("GitHub Desktop","GitHub.GitHubDesktop","https://desktop.github.com/","WinGet"),
        new("Python 3.13","Python.Python.3.13","https://www.python.org/downloads/","WinGet"),
        new("7-Zip","7zip.7zip","https://www.7-zip.org/","WinGet"),
        new("Telegram","Telegram.TelegramDesktop","https://desktop.telegram.org/","WinGet"),
        new("WhatsApp",null,"https://web.whatsapp.com/","Web"),
        new("PokeMMO",null,"https://pokemmo.com/en/downloads/","Instalación guiada")
    ];
    private static string Winget()
    {
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe");
        if(!File.Exists(path))throw new IOException("WinGet no disponible. Instala o actualiza App Installer de Microsoft Store.");
        return path;
    }
    internal static string ValidateId(string id)
    {
        if(!Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z"))throw new ArgumentException("ID de paquete no válido.");
        return id;
    }
    private static ProcessStartInfo Info(IEnumerable<string> args,bool interactive)
    {
        var p=new ProcessStartInfo(Winget()){UseShellExecute=false,CreateNoWindow=!interactive,RedirectStandardOutput=!interactive,RedirectStandardError=!interactive};
        if(!interactive){p.StandardOutputEncoding=Encoding.UTF8;p.StandardErrorEncoding=Encoding.UTF8;}
        foreach(var a in args)p.ArgumentList.Add(a);return p;
    }
    internal static async Task<string> Query(string query,bool exact,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(query)||query.Length>200||query.StartsWith("-"))throw new ArgumentException("Introduce una búsqueda válida.");
        string[] args=exact?["show","--id",ValidateId(query),"--exact","--source","winget","--disable-interactivity"]:["search","--query",query,"--source","winget","--disable-interactivity"];
        return await ReadCommand(args,token);
    }
    internal static Task<string> ListInstalled(bool upgrades,CancellationToken token)=>ReadCommand(upgrades?["list","--upgrade-available","--source","winget","--disable-interactivity"]:["list","--source","winget","--disable-interactivity"],token);
    internal static Task<string> ListExact(string id,CancellationToken token)=>ReadCommand(["list","--id",ValidateId(id),"--exact","--source","winget","--disable-interactivity"],token);
    private static async Task<string> ReadCommand(string[] args,CancellationToken token)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(90));
        using var p=Process.Start(Info(args,false))??throw new IOException("No se pudo iniciar WinGet.");
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        try{await p.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){try{if(!p.HasExited)p.Kill(entireProcessTree:true);}catch{}if(!token.IsCancellationRequested)throw new TimeoutException("WinGet superó 90 segundos.");throw;}
        return $"Código: {p.ExitCode}\n"+await stdout+"\n"+await stderr;
    }
    internal enum Presence{Installed,Missing,Unknown}
    internal static Presence InterpretList(string output,string id)
    {
        ValidateId(id);
        if(output.StartsWith("Código: -1978335212\n",StringComparison.Ordinal))return Presence.Missing;
        if(output.StartsWith("Código: 0\n",StringComparison.Ordinal)&&Regex.IsMatch(output,@"(?im)^.+\s"+Regex.Escape(id)+@"\s+\S+"))return Presence.Installed;
        return Presence.Unknown;
    }
    internal static async Task<Presence> Detect(string id,CancellationToken token)=>InterpretList(await ListExact(id,token),id);
    internal static string ProposedFolder(string id)
    {
        ValidateId(id);
        return Path.Combine(PreferredPaths.Target().Root,"Programas",id);
    }
    private static int installing;
    internal static async Task<string> Install(string id,string expectedFolder)
    {
        ValidateId(id);
        if(Interlocked.Exchange(ref installing,1)!=0)throw new IOException("Ya hay una instalación en curso.");
        try{
            var target=PreferredPaths.Target();
            var folder=ProposedFolder(id);
            if(!string.Equals(folder,expectedFolder,StringComparison.OrdinalIgnoreCase))throw new IOException("El destino preferido cambió.");
            PreferredPaths.EnsureSafeDirectory(Path.GetDirectoryName(folder)!,target);
            if(Directory.Exists(folder))PreferredPaths.CheckDirectory(folder);
            if(File.Exists(folder))throw new IOException("La ruta está ocupada por un archivo.");
            using var p=Process.Start(Info(["install","--id",id,"--exact","--source","winget","--location",folder,"--interactive"],true))??throw new IOException("No se pudo iniciar WinGet.");
            await p.WaitForExitAsync();
            if(p.ExitCode!=0)throw new IOException("WinGet terminó con código "+p.ExitCode+". Revisa el instalador; no se confirma la instalación.");
            var inventory=GuardianInventory.Read(CancellationToken.None);
            var check=await ListExact(id,CancellationToken.None);
            var matches=inventory.Where(a=>!string.IsNullOrWhiteSpace(a.Location)&&a.Location.TrimEnd('\\').Equals(folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)).Select(a=>a.Name).Distinct().ToArray();
            return $"WinGet terminó con código {p.ExitCode}. "+(matches.Length==0?"Ruta real no confirmada; revisa inventario e instalador.":"Ruta declarada coincidente: "+string.Join(", ",matches)+". No verifica todos los componentes.")+"\nComprobación posterior:\n"+check;
        }finally{Interlocked.Exchange(ref installing,0);}
    }
    internal static string[] MaintenanceArguments(string operation,string id)
    {
        ValidateId(id);
        if(operation is not ("upgrade" or "repair" or "uninstall"))throw new ArgumentException("Operación no admitida.");
        return [operation,"--id",id,"--exact","--source","winget","--interactive"];
    }
    internal static async Task<string> Maintain(string operation,string id)
    {
        var args=MaintenanceArguments(operation,id);
        if(Interlocked.Exchange(ref installing,1)!=0)throw new IOException("Ya hay una operación de programas en curso.");
        try
        {
            LocalHistory.Add("Programas",id,operation+" autorizado");
            using var process=Process.Start(Info(args,true))??throw new IOException("No se pudo iniciar WinGet.");
            await process.WaitForExitAsync();
            var code=process.ExitCode;
            LocalHistory.Add("Programas",id,operation+" terminó con código "+code);
            var check=await ListExact(id,CancellationToken.None);
            return $"Operación: {operation}. Código WinGet: {code}.\nComprobación posterior:\n{check}";
        }
        finally{Interlocked.Exchange(ref installing,0);}
    }
    internal static void OpenOfficial(ProgramEntry entry)=>Process.Start(new ProcessStartInfo(entry.Url){UseShellExecute=true});
}
