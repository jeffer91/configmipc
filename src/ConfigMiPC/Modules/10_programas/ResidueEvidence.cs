using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ResidueBaseline(Guid Id, DateTimeOffset Date, ResidueCandidate[] Candidates, ReviewFile[]? Temporaries = null);
internal static class ResidueEvidence
{
    private const string Key = "residue-baselines";
    internal static ResidueBaseline[] History() => LocalDatabase.Default.Read<ResidueBaseline[]>(Key) ?? [];
    internal static void Save(Guid id, ResidueCandidate[] candidates, ReviewFile[]? temporaries = null) => LocalDatabase.Default.Write(Key, History().Where(x => x.Id != id).Prepend(new ResidueBaseline(id, DateTimeOffset.Now, candidates.Take(200).ToArray(), temporaries?.Take(100).ToArray())).Take(100).ToArray());
    internal static bool Same(ResidueCandidate a, ResidueCandidate b) => a.Kind == b.Kind && string.Equals(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
    internal static bool Overlaps(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b) || !Path.IsPathFullyQualified(a) || !Path.IsPathFullyQualified(b))
            return false;
        try
        {
            a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
            b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
            return RuleStore.Under(a, b) || RuleStore.Under(b, a);
        }
        catch (ArgumentException) { return false; }
    }
    internal static ResidueCandidate[] Compare(ResidueCandidate[] current, ResidueCandidate[]? before, GuardianApp[] installed)
    {
        return current.Select(c =>
        {
            var shared = (c.Kind is "Carpeta" or "Instalación restante") && installed.Any(a => Overlaps(c.Location, a.Location));
            var evidence = shared ? "Posible ubicación compartida; no retirar." : before is null ? "Sin inventario previo; propiedad no demostrada." : before.Any(b => Same(b, c)) ? "Presente antes y después; no demuestra exclusividad." : "No observado antes; puede ser nuevo o haber quedado fuera de la revisión.";
            return c with
            {
                Evidence = evidence + " " + c.Evidence
            };
        }).ToArray();
    }
    internal static ResidueCandidate[] Review(UninstallReviewRecord record, CancellationToken token)
    {
        if (!UninstallReview.History().Contains(record))
            throw new IOException("Registro de desinstalación no vigente.");
        var installed = GuardianInventory.Read(token);
        if (installed.Any(a => a.Key == record.App.Key || string.Equals(a.Name, record.App.Name, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("El programa todavía figura en el inventario.");
        var after = ResidueReview.Scan(record.App, token);
        token.ThrowIfCancellationRequested();
        var current = GuardianInventory.Read(token);
        if (current.Any(a => a.Key == record.App.Key || string.Equals(a.Name, record.App.Name, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Cambió el inventario durante la revisión.");
        return Compare(after, History().FirstOrDefault(x => x.Id == record.Id)?.Candidates, current);
    }
}
