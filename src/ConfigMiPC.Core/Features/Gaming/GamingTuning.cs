using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GamingChange(GameIdentity Game, string? OriginalPlan, string? TargetPlan, ProcessPriorityClass? OriginalPriority, bool PriorityRequested, bool AutoRestore = false);
internal static class GamingTuning
{
    private const string Key = "gaming-change";
    private const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    internal static GamingChange? Pending() => LocalDatabase.Default.Read<GamingChange>(Key);
    private static void Save(GamingChange? change) => LocalDatabase.Default.Write<GamingChange?>(Key, change);
    private static Process Open(GameIdentity game)
    {
        var p = Process.GetProcessById(game.Id);
        try
        {
            if (p.HasExited || p.StartTime.ToUniversalTime().Ticks != game.Started || !string.Equals(p.ProcessName, game.Name, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Identidad del juego cambió.");
            return p;
        }
        catch { p.Dispose(); throw; }
    }
    internal static async Task Apply(bool energy, bool priority, CancellationToken token, bool autoRestore = false)
    {
        if (!energy && !priority)
            throw new IOException("Selecciona un ajuste.");
        if (Pending() is not null)
            throw new IOException("Existe una restauración pendiente.");
        var session = GamingSession.Current();
        if (session is null || !GamingSession.Active())
            throw new IOException("Autoriza primero la sesión.");
        using var p = Open(session.Game);
        if (energy && ProfileService.Load().BeforePlan is not null)
            throw new IOException("Restaura primero el cambio energético del perfil anterior.");
        if (energy && PerformanceService.LowBattery())
            throw new IOException("Batería baja.");
        var original = energy ? await ProfileService.Active(token) : null;
        var target = energy && original != HighPerformance ? HighPerformance : null;
        if (target is not null && !(await ProfileService.Plans(token)).Contains(target, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Plan Alto rendimiento no disponible.");
        ProcessPriorityClass? prior = priority ? p.PriorityClass : null;
        bool changePriority = prior == ProcessPriorityClass.Normal;
        token.ThrowIfCancellationRequested();
        if (!GamingSession.Active())
            throw new IOException("La sesión terminó.");
        Save(new(session.Game, original, target, prior, changePriority, autoRestore));
        if (target is not null)
            await ProfileService.SetGamingPlan(target, token);
        if (changePriority)
        {
            using var current = Open(session.Game);
            if (current.PriorityClass != prior)
                throw new IOException("La prioridad cambió externamente.");
            current.PriorityClass = ProcessPriorityClass.AboveNormal;
            if (current.PriorityClass != ProcessPriorityClass.AboveNormal)
                throw new IOException("Prioridad no confirmada.");
        }
        LocalHistory.Add("Gaming", session.Game.Name, "Ajustes autorizados; restauración pendiente");
    }
    internal static async Task<bool> RestoreEnded(CancellationToken token)
    {
        var change = Pending();
        if (change is null || !change.AutoRestore || GamingSession.KnownGameOrRecordingRunning() || GamingSession.Probe(change.Game) != GamingSession.IdentityStatus.Ended)
            return false;
        await Restore(token);
        return true;
    }
    internal static async Task Restore(CancellationToken token)
    {
        var change = Pending() ?? throw new IOException("No hay ajustes pendientes.");
        var identity = GamingSession.Probe(change.Game);
        if (identity == GamingSession.IdentityStatus.Unknown)
            throw new IOException("No se confirmó el estado del proceso original; se conserva la restauración pendiente.");
        if (change.PriorityRequested && identity == GamingSession.IdentityStatus.Active)
        {
            using var p = Open(change.Game);
            if (p.PriorityClass == ProcessPriorityClass.AboveNormal)
            {
                p.PriorityClass = change.OriginalPriority!.Value;
                if (p.PriorityClass != change.OriginalPriority.Value)
                    throw new IOException("Prioridad original no confirmada.");
            }
        }
        if (change.TargetPlan is not null && await ProfileService.Active(token) == change.TargetPlan)
            await ProfileService.SetGamingPlan(change.OriginalPlan!, token);
        LocalHistory.Add("Gaming", change.Game.Name, "Restauración revisada; cambios externos conservados");
        Save(null);
    }
}
