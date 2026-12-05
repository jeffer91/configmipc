using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record HistoryItem(DateTimeOffset Date, string Kind, string Subject, string State, string? Detail = null);

internal static class HistoryWriter
{
    internal static void Add(string kind, string subject, string state, LocalDatabase? database = null)
    {
        var now = DateTimeOffset.Now;
        (database ?? LocalDatabase.Default).Append(now, new HistoryItem(now, kind, subject, state));
    }
}
