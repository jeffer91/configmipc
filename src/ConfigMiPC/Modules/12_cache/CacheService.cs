using System.IO;
using System.Text.Json;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal static class CacheService
{
    internal static string Variable(string tool)=>tool switch{"npm"=>"NPM_CONFIG_CACHE","pip"=>"PIP_CACHE_DIR",_=>throw new ArgumentException("Caché no compatible.")};
    internal static string? Current(string tool)=>Environment.GetEnvironmentVariable(Variable(tool),EnvironmentVariableTarget.User);
    internal static string Destination(string tool){_=Variable(tool);return Path.Combine(PreferredPaths.Target().Root,"Cache",tool.ToUpperInvariant());}
    internal static string[] ConfigureAll(CancellationToken token,IProgress<(int Done,int Total,string Stage)>? progress=null)
    {
        var results=new List<string>();
        foreach(var tool in new[]{"npm","pip"})
        {
            token.ThrowIfCancellationRequested();progress?.Report((results.Count,2,tool));
            try{var dest=Destination(tool);if(!string.Equals(Current(tool),dest,StringComparison.OrdinalIgnoreCase))Configure(tool,dest);else PreferredPaths.CheckDirectory(dest);results.Add(tool+": variable y carpeta verificadas; uso real por comprobar");}
            catch(Exception ex){results.Add(tool+": revisar — "+ex.Message);}
            progress?.Report((results.Count,2,tool));
        }
        return results.ToArray();
    }
    internal static void Configure(string tool,string expected)
    {
        var target=PreferredPaths.Target();var dest=Destination(tool);
        if(!string.Equals(dest,expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Destino cambiado.");
        PreferredPaths.EnsureSafeDirectory(dest,target);
        var variable=Variable(tool);var old=Current(tool);
        var local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ConfigMiPC","cache-history");Directory.CreateDirectory(local);
        var record=Path.Combine(local,Guid.NewGuid().ToString("N")+".json");
        File.WriteAllText(record,JsonSerializer.Serialize(new{Variable=variable,Old=old,New=dest,Date=DateTimeOffset.Now,State="Cambio solicitado"}));
        Environment.SetEnvironmentVariable(variable,dest,EnvironmentVariableTarget.User);
        if(Current(tool)!=dest)throw new IOException("No se verificó la variable de usuario.");
        File.WriteAllText(record,JsonSerializer.Serialize(new{Variable=variable,Old=old,New=dest,Date=DateTimeOffset.Now,State="Variable verificada; uso por herramienta pendiente"}));
    }
}
