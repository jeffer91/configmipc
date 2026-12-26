using System.Diagnostics;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GameIdentity(string Name, int Id, long Started);
internal sealed record GamingAuthorization(GameIdentity Game, DateTimeOffset Date, bool AdaptiveReview = false);
// Lo que está abierto ahora: un juego o una grabación.
internal sealed record PlayingNow(string Name, bool Game);
internal static class GamingSession
{
    private static readonly string[] RecordingNames = ["obs64", "obs32"];
    internal static bool RecordingRunning() => GameList.FirstRunning(RecordingNames) is not null;
    internal static GameIdentity[] Detect()
    {
        var found = new List<GameIdentity>();
        foreach (var name in GameList.Names())
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    try
                    {
                        found.Add(new(name, p.Id, p.StartTime.ToUniversalTime().Ticks));
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        return found.ToArray();
    }
    internal static PlayingNow? Playing() => GameList.Running() is { } game ? new(GameList.Display(game), true) : RecordingRunning() ? new("OBS", false) : null;
    internal static bool KnownGameRunning() => GameList.Running() is not null;
    internal static bool KnownGameOrRecordingRunning() => GameList.FirstRunning([.. GameList.Names(), .. RecordingNames]) is not null;
    internal enum IdentityStatus
    {
        Active, Ended, Unknown
    }
    internal static IdentityStatus Probe(GameIdentity game)
    {
        try
        {
            using var p = Process.GetProcessById(game.Id);
            if (p.HasExited || p.StartTime.ToUniversalTime().Ticks != game.Started)
                return IdentityStatus.Ended;
            return string.Equals(p.ProcessName, game.Name, StringComparison.OrdinalIgnoreCase) ? IdentityStatus.Active : IdentityStatus.Unknown;
        }
        catch (ArgumentException) { return IdentityStatus.Ended; }
        catch (InvalidOperationException) { return IdentityStatus.Unknown; }
        catch (System.ComponentModel.Win32Exception) { return IdentityStatus.Unknown; }
    }
    internal static GamingAuthorization? Current() => LocalDatabase.Default.Read<GamingAuthorization>("gaming-authorization");
    internal static void Authorize(GameIdentity game, bool adaptiveReview = false)
    {
        if (GamingTuning.Pending() is { } pending && pending.Game != game)
            throw new InvalidOperationException("Restaura los ajustes de la sesión anterior antes de autorizar otro juego.");
        if (!Detect().Contains(game))
            throw new InvalidOperationException("El juego ya no está activo.");
        LocalDatabase.Default.Write("gaming-authorization", new GamingAuthorization(game, DateTimeOffset.Now, adaptiveReview));
        LocalHistory.Add("Gaming", game.Name, adaptiveReview ? "Sesión autorizada; diagnóstico ligero autorizado." : "Sesión autorizada; sin diagnóstico periódico.");
    }
    internal static bool Active() => Current() is { } session && Probe(session.Game) == IdentityStatus.Active;
}
