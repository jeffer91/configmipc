using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record GamingClosure(Guid Id, GameIdentity Game, GamingApplication App, DateTimeOffset Date, string State);
internal static class GamingClosureJournal
{
    internal static GamingClosure[] History(LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Read<GamingClosure[]>("gaming-closures") ?? [];
    private static void Save(GamingClosure row, LocalDatabase? db = null)
    {
        db ??= LocalDatabase.Default;
        var old = History(db);
        if (old.Length >= 300 && !old.Any(x => x.Id == row.Id) && old.All(x => x.State != "Reapertura revisada por usuario" && x.State != "Solicitud no enviada"))
            throw new InvalidOperationException("Historial de cierres lleno; revisa sesiones anteriores.");
        var rows = old.Where(x => x.Id != row.Id).Prepend(row).ToList();
        if (rows.Count > 300)
        {
            var i = rows.FindLastIndex(x => x.State is "Reapertura revisada por usuario" or "Solicitud no enviada");
            if (i >= 0)
                rows.RemoveAt(i);
        }
        db.Write("gaming-closures", rows.ToArray());
    }
    internal static bool NeedsReview(GamingClosure row) => row.State is not ("Reapertura revisada por usuario" or "Solicitud no enviada");
    internal static GamingClosure[] ReviewOrder(GamingClosure[] rows) => rows.OrderByDescending(NeedsReview).ThenByDescending(x => x.Date).ToArray();
    internal static GamingClosure Begin(GameIdentity game, GamingApplication app)
    {
        var row = new GamingClosure(Guid.NewGuid(), game, app, DateTimeOffset.Now, "Solicitud pendiente de confirmar");
        Save(row);
        return row;
    }
    internal static void Update(GamingClosure row, bool sent) => Save(row with { State = sent ? "Solicitud enviada; verificar estado" : "Solicitud no enviada" });
    internal static string Review(GamingClosure row)
    {
        if (row.State is "Reapertura revisada por usuario" or "Solicitud no enviada")
            return row.State;
        return GamingApplications.VerifyExit(row.App);
    }
    internal static void MarkReviewed(GamingClosure row)
    {
        if (!History().Contains(row))
            throw new InvalidOperationException("Registro no vigente.");
        if (GamingSession.Probe(row.Game) != GamingSession.IdentityStatus.Ended || GamingSession.KnownGameOrRecordingRunning())
            throw new InvalidOperationException("Espera a que termine Gaming o grabación.");
        Save(row with
        {
            State = "Reapertura revisada por usuario"
        });
    }
}
