using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Juegos conocidos más los que añade el usuario. Solo se mira el nombre del proceso: nunca se abre ni se modifica el juego.
internal static class GameList
{
    private const string Key = "games-custom";
    private static readonly string[] BuiltIn = ["FC25", "FC26", "FC26Trial", "FC27", "PokeMMO"];
    private static readonly string[] NotGames = ["explorer", "ConfigMiPC", "svchost", "dwm", "winlogon", "csrss", "services", "lsass", "cmd", "powershell",
        "steam", "EADesktop", "EpicGamesLauncher", "chrome", "msedge", "brave", "firefox"];
    private static readonly object Sync = new();
    private static string[]? cached;
    private static long cachedAt;
    internal static string[] Custom() => LocalDatabase.Default.Read<string[]>(Key) ?? [];
    internal static string[] Names()
    {
        lock (Sync)
        {
            if (cached is not null && Environment.TickCount64 - cachedAt < 10000)
                return cached;
            try
            {
                cached = BuiltIn.Concat(Custom()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (Exception ex) { Trace.WriteLine("Juegos: " + ex.Message); cached ??= BuiltIn; }
            cachedAt = Environment.TickCount64;
            return cached;
        }
    }
    internal static string NameFrom(string executable)
    {
        var name = Path.GetFileNameWithoutExtension(executable);
        if (!string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase) || name.Length is < 2 or > 80)
            throw new InvalidOperationException("Elige el archivo .exe del juego.");
        if (NotGames.Contains(name, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ese programa no es un juego.");
        return name;
    }
    internal static string Add(string executable)
    {
        var name = NameFrom(executable);
        Save(Custom().Append(name));
        return name;
    }
    internal static void Remove(string name) => Save(Custom().Where(x => !string.Equals(x, name, StringComparison.OrdinalIgnoreCase)));
    private static void Save(IEnumerable<string> names)
    {
        LocalDatabase.Default.Write(Key, names.Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToArray());
        lock (Sync)
            cached = null;
    }
    internal static string Display(string name) => name.ToUpperInvariant() switch
    {
        "FC25" => "FC 25",
        "FC26" => "FC 26",
        "FC26TRIAL" => "FC 26 (prueba)",
        "FC27" => "FC 27",
        _ => name
    };
    // Una sola lectura de la lista de procesos, sin abrir ninguno.
    internal static string? FirstRunning(IReadOnlyCollection<string> names)
    {
        string? found = null;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    found ??= names.FirstOrDefault(n => string.Equals(n, process.ProcessName, StringComparison.OrdinalIgnoreCase));
                }
                catch (InvalidOperationException) { }
            }
        }
        return found;
    }
    internal static string? Running() => FirstRunning(Names());
}
