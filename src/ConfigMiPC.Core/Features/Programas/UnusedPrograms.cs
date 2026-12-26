using System.IO;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record UnusedProgram(string Name, DateTime LastUse);
// Programas que no abres hace meses, según el registro de uso de Windows. Si no hay dato de uso, no se afirma nada.
internal static class UnusedPrograms
{
    private const string Assist = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
    internal static readonly TimeSpan Age = TimeSpan.FromDays(90);
    internal static string Decode(string text) => string.Concat(text.Select(c => c is >= 'a' and <= 'z' ? (char)((c - 'a' + 13) % 26 + 'a') : c is >= 'A' and <= 'Z' ? (char)((c - 'A' + 13) % 26 + 'A') : c));
    // El registro de uso abrevia algunas carpetas con un identificador.
    internal static string Expand(string path)
    {
        foreach (var (id, folder) in new[] { ("{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles), ("{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86),
            ("{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows) })
            if (path.StartsWith(id, StringComparison.OrdinalIgnoreCase))
                return Environment.GetFolderPath(folder) + path[id.Length..];
        return path;
    }
    private static Dictionary<string, DateTime> Uses()
    {
        var uses = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        using var root = Registry.CurrentUser.OpenSubKey(Assist);
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var count = root!.OpenSubKey(id + @"\Count");
            foreach (var name in count?.GetValueNames() ?? [])
            {
                if (count!.GetValue(name) is not byte[] { Length: >= 68 } data || BitConverter.ToInt64(data, 60) is var ticks && ticks <= 0)
                    continue;
                var path = Expand(Decode(name));
                if (!Path.IsPathFullyQualified(path))
                    continue;
                var when = DateTime.FromFileTimeUtc(ticks);
                if (!uses.TryGetValue(path, out var old) || when > old)
                    uses[path] = when;
            }
        }
        return uses;
    }
    internal static UnusedProgram[] Match(IEnumerable<GuardianApp> apps, IReadOnlyDictionary<string, DateTime> uses, DateTime now)
    {
        var found = new List<UnusedProgram>();
        foreach (var app in apps)
        {
            var location = app.Location.Trim().Trim('"');
            if (location.Length < 4 || !Path.IsPathFullyQualified(location) || Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(location)) is null)
                continue;
            var folder = Path.TrimEndingDirectorySeparator(location) + "\\";
            var times = uses.Where(u => u.Key.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).Select(u => u.Value).ToArray();
            if (times.Length > 0 && now - times.Max() > Age)
                found.Add(new(app.Name, times.Max()));
        }
        return found.DistinctBy(f => f.Name).OrderBy(f => f.LastUse).Take(12).ToArray();
    }
    internal static UnusedProgram[] Read(CancellationToken token)
    {
        // Lo que está abierto ahora se está usando, aunque Windows no lo haya anotado.
        var running = GamingApplications.Closable().Select(a => a.Name).ToArray();
        return Match(GuardianInventory.Read(token), Uses(), DateTime.UtcNow).Where(p => !running.Any(r => p.Name.Contains(r, StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}
