using System.Xml.Linq;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record StartupImpactRow(string Date, string Event, string Name, long? Milliseconds, long? Degradation);
internal static class StartupImpact
{
    internal static StartupImpactRow[] Parse(string xml)
    {
        var doc = XDocument.Parse(xml);
        return doc.Descendants().Where(e => e.Name.LocalName == "Event").Take(40).Select(e =>
        {
            string? Field(string n) => e.Descendants().FirstOrDefault(x => x.Name.LocalName == "Data" && (string?)x.Attribute("Name") == n)?.Value;
            string? Sys(string n) => e.Descendants().FirstOrDefault(x => x.Name.LocalName == n)?.Value;
            long? Number(string n) => long.TryParse(Field(n), out var value) && value >= 0 ? value : null;
            var id = Sys("EventID") ?? "";
            var date = e.Descendants().FirstOrDefault(x => x.Name.LocalName == "TimeCreated")?.Attribute("SystemTime")?.Value ?? "";
            return new StartupImpactRow(date, id, id == "100" ? "Arranque global" : Field("FriendlyName") ?? Field("Name") ?? "Componente no identificado", id == "100" ? Number("BootTime") : Number("TotalTime"), Number("DegradationTime"));
        }).Where(r => r.Event == "100" || r.Event == "101").ToArray();
    }
    internal static async Task<StartupImpactRow[]> Read(CancellationToken token)
    {
        var xml = await WindowsQuery.Run("wevtutil.exe", ["qe", "Microsoft-Windows-Diagnostics-Performance/Operational", "/q:*[System[(EventID=100 or EventID=101)]]", "/rd:true", "/c:40", "/f:xml", "/e:Events"], token, 15, true);
        if (string.IsNullOrWhiteSpace(xml))
            return [];
        return Parse(xml);
    }
}
