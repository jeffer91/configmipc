using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record UninstallReviewRecord(Guid Id, DateTimeOffset Date, GuardianApp App, string State);
internal static class UninstallReview
{
    internal static UninstallReviewRecord[] History() => LocalDatabase.Default.Read<UninstallReviewRecord[]>("uninstall-review") ?? [];
    private static void Save(UninstallReviewRecord record) => LocalDatabase.Default.Write("uninstall-review", History().Where(x => x.Id != record.Id).Prepend(record).Take(200).ToArray());
    internal static UninstallReviewRecord Begin(GuardianApp selected, CancellationToken token = default)
    {
        var current = GuardianInventory.Read(token).SingleOrDefault(a => a.Key == selected.Key);
        if (current is null || current != selected)
            throw new InvalidOperationException("El inventario cambió. Actualiza antes de continuar.");
        var record = new UninstallReviewRecord(Guid.NewGuid(), DateTimeOffset.Now, current, "Pendiente de desinstalación oficial");
        var baseline = ResidueReview.Scan(current, token);
        var temporaries = ResidueRecovery.CaptureBefore(current, baseline, token);
        token.ThrowIfCancellationRequested();
        if (!GuardianInventory.Read(token).Contains(current))
            throw new IOException("El inventario cambió durante la captura previa.");
        ResidueEvidence.Save(record.Id, baseline, temporaries);
        Save(record);
        // Windows owns the uninstaller selection and confirmation. Never execute registry command strings.
        using var process = Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });
        return record;
    }
    internal static string Inspect(UninstallReviewRecord record)
    {
        if (!History().Contains(record))
            throw new IOException("Registro de desinstalación no vigente.");
        var apps = GuardianInventory.Read(CancellationToken.None);
        if (apps.Any(a => a.Key == record.App.Key || string.Equals(a.Name, record.App.Name, StringComparison.OrdinalIgnoreCase)))
            return "El programa todavía figura en el inventario. No se confirma desinstalación.";
        var location = record.App.Location;
        string detail = "Entrada ya no detectada. No se garantiza que el programa se haya eliminado.";
        if (!string.IsNullOrWhiteSpace(location) && Path.IsPathFullyQualified(location))
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
            if (!string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase) && Directory.Exists(root))
            {
                var shared = apps.Any(a => !string.IsNullOrWhiteSpace(a.Location) && Path.IsPathFullyQualified(a.Location) && Overlaps(root, a.Location));
                detail += "\nCarpeta declarada aún presente: " + root + (shared ? " (posiblemente compartida)." : " (propiedad exclusiva no verificada).");
            }
        }
        Save(record with
        {
            State = detail
        });
        return detail;
    }
    private static bool Overlaps(string a, string b)
    {
        a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
        b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
