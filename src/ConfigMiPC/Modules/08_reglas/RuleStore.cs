using System.IO;
using System.Text.Json;
namespace ConfigMiPC.Modules;
internal sealed record PersonalRule(Guid Id,string Folder,string Extension,long MinimumMB,int MinimumAgeDays,bool Enabled)
{
    public string Action => "Recomendar traslado asistido";
}
internal sealed record PersonalException(Guid Id,string Path,bool Folder,bool Enabled);
internal sealed record RuleSettings(int Level=2,PersonalRule[]? Rules=null,PersonalException[]? Exceptions=null);
internal static class RuleStore
{
    private static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ConfigMiPC","rules.json");
    internal static RuleSettings Load()
    {
        var s=File.Exists(FileName)?JsonSerializer.Deserialize<RuleSettings>(File.ReadAllText(FileName))??throw new IOException("Reglas no legibles."):new RuleSettings();
        if(s.Level is <1 or >4)throw new IOException("Nivel de automatización inválido.");
        return s with {Rules=s.Rules??[],Exceptions=s.Exceptions??[]};
    }
    internal static void Change(Func<RuleSettings,RuleSettings> edit)
    {
        using var gate=new Mutex(false,@"Local\ConfigMiPC.Rules");
        bool owned;
        try{owned=gate.WaitOne(TimeSpan.FromSeconds(3));}catch(AbandonedMutexException){owned=true;}
        if(!owned)throw new IOException("Reglas ocupadas por otra instancia.");
        try
        {
            var s=edit(Load());
            if(s.Rules!.Length>500||s.Exceptions!.Length>500)throw new IOException("Máximo de 500 reglas y 500 excepciones.");
            var directory=Path.GetDirectoryName(FileName)!;Directory.CreateDirectory(directory);
            var temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(stream,s);stream.Flush(true);}File.Move(temp,FileName,true);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        finally{gate.ReleaseMutex();}
    }
    internal static bool Under(string path,string root)=>string.Equals(path,root,StringComparison.OrdinalIgnoreCase)||path.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    internal static string ValidateScope(string raw,bool folder)
    {
        if(!Path.IsPathFullyQualified(raw)||raw.StartsWith(@"\\")||raw.Length<4||raw[2..].Contains(':'))throw new IOException("Usa una ruta local absoluta.");
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!AuditService.WatchRoots(CancellationToken.None).Any(r=>Under(path,r))||!AuditService.AllowedPath(path,profile)||(folder?!Directory.Exists(path):!File.Exists(path)))throw new IOException("Selecciona un archivo o carpeta personal existente dentro del alcance elegible.");
        return path;
    }
    internal static PersonalRule NewRule(string folder,string ext,long mb,int days)
    {
        folder=ValidateScope(folder,true);ext=ext.Trim().ToLowerInvariant();
        if(ext.Length<2||ext.Length>12||ext[0]!='.'||ext.Skip(1).Any(c=>!char.IsAsciiLetterOrDigit(c))||!AuditService.Classify(ext).Assessment.StartsWith("Revisar posible traslado",StringComparison.Ordinal))throw new IOException("Extensión de archivo personal no admitida.");
        if(mb<0||mb>100000||days<0||days>3650)throw new IOException("Tamaño o antigüedad fuera de límites.");
        return new(Guid.NewGuid(),folder,ext,mb,days,true);
    }
    internal static bool Excluded(string path,RuleSettings s)=>s.Exceptions!.Any(e=>e.Enabled&&(e.Folder?Under(path,e.Path):string.Equals(path,e.Path,StringComparison.OrdinalIgnoreCase)));
    internal static PersonalRule? Match(AuditItem item,RuleSettings s)
    {
        if(Excluded(item.Path,s)||!item.Assessment.StartsWith("Revisar posible traslado",StringComparison.Ordinal))return null;
        return s.Rules!.Where(r=>r.Enabled&&Under(item.Path,r.Folder)&&string.Equals(Path.GetExtension(item.Path),r.Extension,StringComparison.OrdinalIgnoreCase)&&item.Bytes>=r.MinimumMB*1048576L&&item.Modified.ToUniversalTime()<=DateTime.UtcNow.AddDays(-r.MinimumAgeDays)).OrderByDescending(r=>r.Folder.Length).ThenByDescending(r=>r.MinimumMB).FirstOrDefault();
    }
    internal static void AssertAllowed(string path)
    {
        if(Excluded(path,Load()))throw new IOException("Ruta excluida por una preferencia del usuario. No se permite el traslado.");
    }
}
