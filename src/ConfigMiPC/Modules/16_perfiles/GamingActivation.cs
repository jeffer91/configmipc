using System.IO;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class GamingActivation
{
    internal static async Task<string> Activate(GameIdentity game, GamingPreference preference, GamingApplication[] apps, CancellationToken token, bool rememberClosures = false)
    {
        if (GamingPreferences.Canonical(game.Name) != preference.Game)
            throw new IOException("El perfil no corresponde al juego.");
        if (GamingTuning.Pending() is not null)
            throw new IOException("Restaura los ajustes anteriores antes de iniciar otra optimización.");
        if (!GamingSession.Detect().Contains(game))
            throw new IOException("El juego ya no está activo.");
        var currentApps = GamingApplications.Read();
        if (apps.Length > 20 || apps.Select(a => (a.Id, a.Started)).Distinct().Count() != apps.Length || !apps.All(a => currentApps.Any(current => GamingApplications.SameProcess(current, a))))
            throw new IOException("Cambió la lista de aplicaciones; actualízala.");
        if ((preference.Energy || preference.Priority) && preference.AutoRestore && (!GuardianStore.Settings().Enabled || !GuardianStore.State().IsRecent))
            throw new IOException("Activa Guardian y comprueba su actividad antes de autorizar restauración automática, o elige restauración manual.");
        token.ThrowIfCancellationRequested();
        GamingSession.Authorize(game, preference.AdaptiveReview);
        var result = new List<string> { "Sesión autorizada: " + game.Name, preference.AdaptiveReview ? "Diagnóstico ligero autorizado para esta sesión (requiere Guardian activo)." : "Sin diagnóstico periódico autorizado para esta sesión." };
        if (preference.Energy || preference.Priority)
        {
            await GamingTuning.Apply(preference.Energy, preference.Priority, token, preference.AutoRestore);
            result.Add("Ajustes de energía/prioridad seleccionados revisados; registro de restauración disponible.");
        }
        if (rememberClosures)
            GamingPreferences.RememberClosures(game.Name, apps.Select(a => a.Name));
        var requested = new List<GamingApplication>();
        var memoryBefore = PerformanceService.MemoryLoad();
        foreach (var app in apps)
        {
            token.ThrowIfCancellationRequested();
            if (!GamingSession.Active() || GamingSession.Current()?.Game != game)
            {
                result.Add("Juego finalizado; no se solicitarán más cierres.");
                break;
            }
            try
            {
                var close = GamingApplications.RequestCloseCore(app);
                result.Add(app.Name + ": " + close.Message);
                if (close.Requested)
                    requested.Add(app);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { result.Add(app.Name + ": no completado: " + ex.Message); }
        }
        if (requested.Count > 0)
        {
            await Task.Delay(2000, token);
            foreach (var app in requested)
            {
                var verified = GamingApplications.VerifyExit(app);
                result.Add(app.Name + " · PID " + app.Id + ": " + verified);
                LocalHistory.Add("Gaming", app.Name, verified);
            }
            var memoryAfter = PerformanceService.MemoryLoad();
            if (memoryBefore is uint before && memoryAfter is uint after)
                result.Add($"RAM global antes: {before}% · después: {after}% · cambio: {(long)after - before:+0;-0;0} puntos porcentuales. No atribuye memoria liberada a los cierres.");
        }
        result.Add("Guardian aplaza revisiones intensivas cuando detecta un juego conocido. Cierres solicitados no equivalen a aplicaciones cerradas.");
        LocalHistory.Add("Gaming", game.Name, "Activación conjunta autorizada; " + apps.Length + " candidatos de cierre seleccionados.");
        return string.Join(Environment.NewLine, result);
    }
}
