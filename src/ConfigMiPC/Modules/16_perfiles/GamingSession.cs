using System.Diagnostics;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;
internal sealed record GameIdentity(string Name,int Id,long Started);
internal sealed record GamingAuthorization(GameIdentity Game,DateTimeOffset Date);
internal static class GamingSession
{
    internal static GameIdentity[] Detect()
    {
        var found=new List<GameIdentity>();
        foreach(var name in new[]{"FC26","FC26Trial","PokeMMO"})
        foreach(var p in Process.GetProcessesByName(name))
        {
            using(p){try{found.Add(new(name,p.Id,p.StartTime.ToUniversalTime().Ticks));}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
        }
        return found.ToArray();
    }
    internal static GamingAuthorization? Current()=>LocalDatabase.Default.Read<GamingAuthorization>("gaming-authorization");
    internal static void Authorize(GameIdentity game)
    {
        if(GamingTuning.Pending() is { } pending&&pending.Game!=game)throw new InvalidOperationException("Restaura los ajustes de la sesión anterior antes de autorizar otro juego.");
        if(!Detect().Contains(game))throw new InvalidOperationException("El juego ya no está activo.");
        LocalDatabase.Default.Write("gaming-authorization",new GamingAuthorization(game,DateTimeOffset.Now));
        LocalHistory.Add("Gaming",game.Name,"Sesión autorizada; solo pausa de análisis");
    }
    internal static bool Active()=>Current() is { } session&&Detect().Contains(session.Game);
}
