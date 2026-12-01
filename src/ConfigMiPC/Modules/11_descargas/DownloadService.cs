using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal static class DownloadService
{
    private static readonly Guid Downloads=new("374DE290-123F-4565-9164-39C4925E467B");
    [DllImport("shell32.dll")]private static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]private static extern int SHSetKnownFolderPath(ref Guid id,uint flags,IntPtr token,string path);
    internal static string Current()
    {
        var id=Downloads;var hr=SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out var p);
        try{Marshal.ThrowExceptionForHR(hr);return Marshal.PtrToStringUni(p)??throw new IOException("Ruta no disponible.");}
        finally{if(p!=IntPtr.Zero)Marshal.FreeCoTaskMem(p);}
    }
    internal static void RestoreEmpty(string expectedCurrent,string previous)
    {
        if(!string.Equals(Current(),expectedCurrent,StringComparison.OrdinalIgnoreCase))throw new IOException("Descargas cambió desde la operación original.");
        BackupService.LocalPath(previous);BackupService.LocalPath(expectedCurrent);
        var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // Restrict reversal to the conventional Downloads folder in the current account.
        if(!string.Equals(previous,Path.Combine(profile,"Downloads"),StringComparison.OrdinalIgnoreCase)||!AuditService.AllowedPath(previous,profile))throw new IOException("La ubicación anterior requiere recuperación manual.");
        if(!string.Equals(expectedCurrent,Path.Combine(Path.GetPathRoot(expectedCurrent)!,"Descargas"),StringComparison.OrdinalIgnoreCase))throw new IOException("Destino anterior no reconocido.");
        PreferredPaths.CheckDirectory(previous);PreferredPaths.CheckDirectory(expectedCurrent);
        if(Directory.EnumerateFileSystemEntries(previous).Any()||Directory.EnumerateFileSystemEntries(expectedCurrent).Any())throw new IOException("Ambas carpetas deben estar vacías. No se trasladan archivos.");
        if(Current()!=expectedCurrent)throw new IOException("La ubicación cambió.");
        var id=Downloads;Marshal.ThrowExceptionForHR(SHSetKnownFolderPath(ref id,0,IntPtr.Zero,previous));
        if(!string.Equals(Current(),previous,StringComparison.OrdinalIgnoreCase))throw new IOException("No se verificó la ubicación restaurada.");
    }
    internal static string Destination()=>Path.Combine(PreferredPaths.Target().Root,"Descargas");
    internal static void RedirectEmpty(string expectedOld,string expectedNew)
    {
        var old=Current();var target=PreferredPaths.Target();var dest=Destination();
        if(!string.Equals(old,expectedOld,StringComparison.OrdinalIgnoreCase)||!string.Equals(dest,expectedNew,StringComparison.OrdinalIgnoreCase))throw new IOException("Las rutas cambiaron desde la vista previa.");
        if(string.Equals(old,dest,StringComparison.OrdinalIgnoreCase))return;
        var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!AuditService.AllowedPath(old,profile)||!AuditService.WatchRoots(CancellationToken.None).Contains(old,StringComparer.OrdinalIgnoreCase))throw new IOException("Descargas está fuera del alcance personal elegible.");
        PreferredPaths.CheckDirectory(old);
        if(Directory.EnumerateFileSystemEntries(old).Any())throw new IOException("La carpeta original contiene elementos. Usa Propiedades > Ubicación tras respaldarlos.");
        PreferredPaths.EnsureSafeDirectory(dest,target);
        if(Directory.EnumerateFileSystemEntries(dest).Any())throw new IOException("El destino no está vacío.");
        var local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ConfigMiPC","download-history");Directory.CreateDirectory(local);
        var record=Path.Combine(local,Guid.NewGuid().ToString("N")+".json");
        File.WriteAllText(record,JsonSerializer.Serialize(new{Old=old,New=dest,Date=DateTimeOffset.Now,State="Cambio solicitado"}));
        if(Directory.EnumerateFileSystemEntries(old).Any()||Directory.EnumerateFileSystemEntries(dest).Any()||Current()!=old)throw new IOException("Las carpetas cambiaron.");
        var id=Downloads;Marshal.ThrowExceptionForHR(SHSetKnownFolderPath(ref id,0,IntPtr.Zero,dest));
        if(!string.Equals(Current(),dest,StringComparison.OrdinalIgnoreCase))throw new IOException("No se pudo verificar la nueva ubicación.");
        File.WriteAllText(record,JsonSerializer.Serialize(new{Old=old,New=dest,Date=DateTimeOffset.Now,State="Verificado"}));
    }
}
