using System.IO;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal static class GamingActivation
{
    internal static async Task<string> Activate(GameIdentity game,GamingPreference preference,GamingApplication[] apps,CancellationToken token)
    {
        if(GamingPreferences.Canonical(game.Name)!=preference.Game)throw new IOException("El perfil no corresponde al juego.");
        if(GamingTuning.Pending() is not null)throw new IOException("Restaura los ajustes anteriores antes de iniciar otra optimización.");
        if(!GamingSession.Detect().Contains(game))throw new IOException("El juego ya no está activo.");
        if(apps.Length>20||apps.Distinct().Count()!=apps.Length||!apps.All(a=>GamingApplications.Read().Any(current=>current.Id==a.Id&&current.Started==a.Started&&string.Equals(current.Name,a.Name,StringComparison.OrdinalIgnoreCase))))throw new IOException("Cambió la lista de aplicaciones; actualízala.");
        if((preference.Energy||preference.Priority)&&preference.AutoRestore&&(!GuardianStore.Settings().Enabled||!GuardianStore.State().IsRecent))throw new IOException("Activa Guardian y comprueba su actividad antes de autorizar restauración automática, o elige restauración manual.");
        token.ThrowIfCancellationRequested();
        GamingSession.Authorize(game);
        var result=new List<string>{"Sesión autorizada: "+game.Name};
        if(preference.Energy||preference.Priority)
        {
            await GamingTuning.Apply(preference.Energy,preference.Priority,token,preference.AutoRestore);
            result.Add("Ajustes de energía/prioridad seleccionados revisados; registro de restauración disponible.");
        }
        foreach(var app in apps)
        {
            token.ThrowIfCancellationRequested();
            if(!GamingSession.Active()||GamingSession.Current()?.Game!=game){result.Add("Juego finalizado; no se solicitarán más cierres.");break;}
            try{result.Add(app.Name+": "+GamingApplications.RequestClose(app));}
            catch(Exception ex) when(ex is not OperationCanceledException){result.Add(app.Name+": no completado: "+ex.Message);}
        }
        result.Add("Guardian aplaza revisiones intensivas cuando detecta un juego conocido. Cierres solicitados no equivalen a aplicaciones cerradas.");
        LocalHistory.Add("Gaming",game.Name,"Activación conjunta autorizada; "+apps.Length+" candidatos de cierre seleccionados.");
        return string.Join(Environment.NewLine,result);
    }
}
