using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GamingChange(GameIdentity Game, string? OriginalPlan, string? TargetPlan, ProcessPriorityClass? OriginalPriority, bool PriorityRequested, bool AutoRestore = false);
// Solo restaura sesiones de versiones anteriores. El modo juego actual está en GameBoost y no toca el proceso del juego.
internal static class GamingTuning
{
    private const string Key = "gaming-change";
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
