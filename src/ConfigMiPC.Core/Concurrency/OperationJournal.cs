namespace ConfigMiPC.Core;

internal sealed record OperationRecord(Guid Id, string Label, DateTimeOffset Created, DateTimeOffset Updated, string State, string Detail);
internal static class OperationJournal
{
    private const string Key = "operation-journal";
    internal static OperationRecord[] Read(LocalDatabase? db = null) => (db ?? LocalDatabase.Default).Read<OperationRecord[]>(Key) ?? [];
    internal static OperationRecord Begin(string label, LocalDatabase? db = null)
    {
        db ??= LocalDatabase.Default;
        var now = DateTimeOffset.Now;
        // Caller holds the foreground reservation. Previous unfinished requests cannot be replayed safely.
        var older = Read(db).Select(x => x.State is "En espera" or "En ejecución" ? x with { State = "Revisión necesaria", Updated = now, Detail = "Solicitud anterior interrumpida; revisar los registros específicos. No se reejecutó." } : x);
        var row = new OperationRecord(Guid.NewGuid(), label, now, now, "En espera", "Solicitud del usuario; no implica autorización de cambios.");
        db.Write(Key, older.Prepend(row).Take(200).ToArray());
        return row;
    }
    internal static void Set(Guid id, string state, string detail, LocalDatabase? db = null)
    {
        db ??= LocalDatabase.Default;
        var rows = Read(db);
        if (!rows.Any(x => x.Id == id))
            throw new InvalidOperationException("Solicitud no registrada.");
        db.Write(Key, rows.Select(x => x.Id == id ? x with { Updated = DateTimeOffset.Now, State = state, Detail = detail.Length > 2000 ? detail[..2000] : detail } : x).ToArray());
    }
}
