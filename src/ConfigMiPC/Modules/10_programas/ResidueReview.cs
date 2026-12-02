using System.IO;
using Microsoft.Win32;
namespace ConfigMiPC.Modules;
internal sealed record ResidueCandidate(string Kind,string Location,string Evidence);
internal static class ResidueReview
{
    internal static ResidueCandidate[] Scan(GuardianApp app,CancellationToken token)
    {
        var result=new List<ResidueCandidate>();
        var name=app.Name.Trim();
        if(name.Length>=3&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&name!="."&&name!="..")
        {
            foreach(var folder in new[]{Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.CommonApplicationData})
            {
                token.ThrowIfCancellationRequested();
                var root=Environment.GetFolderPath(folder);
                if(string.IsNullOrWhiteSpace(root))continue;
                var path=Path.Combine(root,name);
                if(Directory.Exists(path))result.Add(new("Carpeta",path,"Coincidencia exacta de nombre; propiedad no verificada"));
            }
            foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
            {
                token.ThrowIfCancellationRequested();
                try{
                    using var root=RegistryKey.OpenBaseKey(hive,view);
                    using var key=root.OpenSubKey(@"SOFTWARE\"+name);
                    if(key is not null)result.Add(new("Registro",$"{hive} ({view})\\SOFTWARE\\{name}","Coincidencia exacta de nombre; propiedad no verificada"));
                }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            }
        }
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
        {
            token.ThrowIfCancellationRequested();
            try{
                using var root=RegistryKey.OpenBaseKey(hive,view);
                foreach(var subpath in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",@"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"})
                {
                    using var key=root.OpenSubKey(subpath);
                    if(key is null)continue;
                    foreach(var value in key.GetValueNames().Take(500))
                    {
                        token.ThrowIfCancellationRequested();
                        if(ReferencesInstall(key.GetValue(value)?.ToString(),app.Location))
                            result.Add(new("Inicio automático",$"{hive} ({view})\\{subpath} : {value}","Ruta declarada en comando; propiedad no verificada"));
                    }
                }
            }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        using(var services=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
        if(services is not null)
        foreach(var id in services.GetSubKeyNames().Take(5000))
        {
            token.ThrowIfCancellationRequested();
            try{
                using var service=services.OpenSubKey(id);
                if(ReferencesInstall(service?.GetValue("ImagePath")?.ToString(),app.Location))
                    result.Add(new("Servicio",id,"Ruta declarada en ImagePath; propiedad no verificada"));
            }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        return result.Distinct().Take(200).ToArray();
    }
    internal static bool ReferencesInstall(string? command,string? location)
    {
        if(string.IsNullOrWhiteSpace(command)||string.IsNullOrWhiteSpace(location)||!Path.IsPathFullyQualified(location))return false;
        try{
            var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
            if(string.Equals(root,Path.GetPathRoot(root),StringComparison.OrdinalIgnoreCase))return false;
            var expanded=Environment.ExpandEnvironmentVariables(command.Trim()).TrimStart('"');
            return expanded.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
        }catch(ArgumentException){return false;}
    }
}
