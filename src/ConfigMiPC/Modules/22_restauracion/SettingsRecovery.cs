using System.IO;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class SettingsRecovery
{
    internal static void Restore(SettingChange selected)
    {
        var current = LocalHistory.Changes().FirstOrDefault(x => x.File == selected.File);
        if (current != selected)
            throw new IOException("El registro cambió.");
        if (selected.Kind == "cache-history")
        {
            if (selected.State != "Variable verificada; uso por herramienta pendiente")
                throw new IOException("Registro no confirmado o ya revertido.");
            var variable = selected.Variable;
            if (!CacheService.SupportedVariable(variable) || variable is null)
                throw new IOException("Variable no compatible.");
            if (GamingSession.KnownGameOrRecordingRunning())
                throw new IOException("Restauración aplazada durante juego o grabación.");
            if (selected.Volume is not null)
            {
                var root = Path.GetPathRoot(selected.New) ?? throw new IOException("Destino inválido.");
                if (!string.Equals(MigrationNative.VolumeId(root), selected.Volume, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("La identidad del volumen cambió; recuperación manual.");
            }
            if (Environment.GetEnvironmentVariable(variable, EnvironmentVariableTarget.User) != selected.New)
                throw new IOException("El valor actual cambió; no se sobrescribe.");
            if (selected.Old is not null)
            {
                BackupService.LocalPath(selected.Old);
                PreferredPaths.CheckDirectory(selected.Old);
            }
            Environment.SetEnvironmentVariable(variable, selected.Old, EnvironmentVariableTarget.User);
            if (Environment.GetEnvironmentVariable(variable, EnvironmentVariableTarget.User) != selected.Old)
                throw new IOException("No se verificó la restauración.");
        }
        else if (selected.Kind == "download-history")
        {
            if (selected.State is not ("Verificado" or "Verificado; archivos conservados") || selected.Old is null)
                throw new IOException("Registro no confirmado o ya revertido.");
            DownloadService.RestoreEmpty(selected.New, selected.Old, selected.Variable ?? "Downloads", selected.Volume, selected.State == "Verificado; archivos conservados");
        }
        else
            throw new IOException("Ajuste no compatible.");
        var temp = selected.File + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, new
                {
                    selected.Old,
                    selected.New,
                    selected.Date,
                    selected.Variable,
                    selected.Volume,
                    State = "Restaurado"
                });
                file.Flush(true);
            }
            File.Move(temp, selected.File, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        if (selected.Kind == "cache-history")
            DestinationVerification.StopTracking("cache:" + CacheService.Tools.Single(t => CacheService.Variable(t) == selected.Variable));
        else if (selected.Kind == "download-history")
            DestinationVerification.StopTracking("folder:" + (selected.Variable ?? "Downloads"));
        LocalHistory.Add("Restauración", selected.Subject, "Ajuste anterior comprobado");
    }
}
