using System.IO;
using System.Text.Json;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record PreferenceArchiveData(int Version,DateTimeOffset Date,TargetPreference? Target,GuardianSettings Guardian,RuleSettings Rules,GamingPreference[] Games,UsagePreference[] Usage,OptimizationRating[] Feedback,string[] Selected);
internal static class PreferenceArchive
{
    internal static string Export()
    {
        var target=PreferredPaths.Target();var folder=Path.Combine(target.Root,"ConfigMiPC-Respaldo");
        PreferredPaths.EnsureSafeDirectory(folder,target);
        var data=new PreferenceArchiveData(1,DateTimeOffset.Now,PreferenceStore.Load(),GuardianStore.Settings(),RuleStore.Load(),new[]{GamingPreferences.Load("FC26"),GamingPreferences.Load("PokeMMO")},UsagePreferences.Read(),OptimizationFeedback.Read(),LocalDatabase.Default.Read<string[]>("wizard-selected")??[]);
        var path=Path.Combine(folder,"preferencias-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]+".json");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(data,new JsonSerializerOptions{WriteIndented=true});
        if(bytes.Length>4*1048576)throw new IOException("Respaldo demasiado grande.");
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes);stream.Flush(true);}
        LocalHistory.Add("Respaldo",path,"Preferencias exportadas; no incluye archivos personales.");
        return path;
    }
    internal static PreferenceArchiveData Read(string path)
    {
        BackupService.LocalPath(path);PreferredPaths.CheckDirectory(Path.GetDirectoryName(path)!);
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Archivo enlazado no admitido.");
        using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(f.Length>4*1048576)throw new IOException("Respaldo demasiado grande.");
        var d=JsonSerializer.Deserialize<PreferenceArchiveData>(f)??throw new IOException("Respaldo ilegible.");
        if(d.Version!=1||d.Guardian is null||d.Rules is null||d.Games is null||d.Usage is null||d.Feedback is null||d.Selected is null||d.Games.Length>2||d.Usage.Length>5000||d.Feedback.Length>1000||d.Selected.Length>500||d.Rules.Level is <1 or >4||(d.Rules.Rules?.Length??0)>500||(d.Rules.Exceptions?.Length??0)>500)throw new IOException("Formato o límites inválidos.");
        if(d.Games.Any(g=>g is null||g.Game is not ("FC26" or "PokeMMO")||(g.CloseSuggestions?.Length??0)>20||(g.CloseSuggestions??[]).Any(n=>!GamingApplications.Supported(n)))||d.Games.Select(g=>g.Game).Distinct().Count()!=d.Games.Length)throw new IOException("Perfiles Gaming inválidos.");
        if(d.Usage.Any(x=>x is null||string.IsNullOrWhiteSpace(x.Key))||d.Feedback.Any(x=>x is null||string.IsNullOrWhiteSpace(x.Subject)||x.Verdict is not ("Útil" or "No útil" or "Reevaluar"))||d.Selected.Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>300))throw new IOException("Preferencias inválidas.");
        if(d.Guardian.MinimumFileMB<1||d.Guardian.AlertGB<1)throw new IOException("Umbrales inválidos.");
        // Rules are suggestions only; imported scopes must be revalidated against current personal directories.
        foreach(var rule in d.Rules.Rules??[])if(rule is null)throw new IOException("Regla inválida.");else _=RuleStore.NewRule(rule.Folder,rule.Extension,rule.MinimumMB,rule.MinimumAgeDays);
        foreach(var exception in d.Rules.Exceptions??[])if(exception is null)throw new IOException("Excepción inválida.");else _=RuleStore.ValidateScope(exception.Path,exception.Folder);
        return d;
    }
    internal static void Import(PreferenceArchiveData data)
    {
        if(GuardianStore.Settings().Enabled||GamingTuning.Pending() is not null)throw new IOException("Desactiva Guardian y restaura los ajustes Gaming antes de importar.");
        var db=LocalDatabase.Default;
        // Do not restore old process identities, authorizations, installation status or live Windows changes.
        var settings=data.Guardian with{Enabled=false,StartWithWindows=false,Paused=false};
        db.WriteBatch(new Dictionary<string,string>{
            ["guardian-settings"]=JsonSerializer.Serialize(settings),
            ["rules"]=JsonSerializer.Serialize(data.Rules),
            ["gaming-preferences"]=JsonSerializer.Serialize(data.Games),
            ["guardian-usage-preferences"]=JsonSerializer.Serialize(data.Usage),
            ["optimization-feedback"]=JsonSerializer.Serialize(data.Feedback),
            ["wizard-selected"]=JsonSerializer.Serialize(data.Selected)
        });
        // The saved drive identity is informational; selecting it again is a separate authorized step.
        LocalHistory.Add("Respaldo","Preferencias","Importadas; Guardian desactivado y unidad pendiente de revisión.");
    }
}
