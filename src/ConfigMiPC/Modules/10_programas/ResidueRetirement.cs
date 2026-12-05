using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ResidueRetirementEvent(Guid Id, DateTimeOffset Date, string Program, string Path, string State);
internal static class ResidueRetirement
{
    internal static ResidueRetirementEvent[] History() => LocalDatabase.Default.Read<ResidueRetirementEvent[]>("residue-retirement") ?? [];
    private static void Save(ResidueRetirementEvent e) => LocalDatabase.Default.Write("residue-retirement", History().Where(x => x.Id != e.Id).Prepend(e).Take(200).ToArray());
    internal static void RemoveEmptyInstallFolder(UninstallReviewRecord record, CancellationToken token)
    {
        // No recursive deletion, no registry or service changes. Only the recorded empty install directory.
        if (!UninstallReview.History().Contains(record))
            throw new IOException("Registro de desinstalación no vigente.");
        var app = record.App;
        if (string.IsNullOrWhiteSpace(app.Location) || !Path.IsPathFullyQualified(app.Location))
            throw new IOException("Ubicación no confirmada.");
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(app.Location));
        var allowed = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) };
        if (!allowed.Any(root => !string.IsNullOrWhiteSpace(root) && string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Solo carpetas vacías directamente bajo Archivos de programa.");
        if (!string.Equals(Path.GetFileName(path), app.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new IOException("El nombre de la carpeta no coincide exactamente con el programa.");
        CleanupService.Exclusive(() =>
        {
            token.ThrowIfCancellationRequested();
            var apps = GuardianInventory.Read(token);
            if (apps.Any(a => a.Key == app.Key || string.Equals(a.Name, app.Name, StringComparison.OrdinalIgnoreCase) || Shares(a.Location, path)))
                throw new IOException("Programa aún registrado o ubicación posiblemente compartida.");
            PreferredPaths.CheckDirectory(path);
            RuleStore.AssertAllowed(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(path).Any())
                throw new IOException("La carpeta no está vacía o es un enlace.");
            SafetyGate.RequireRetirement();
            var e = new ResidueRetirementEvent(Guid.NewGuid(), DateTimeOffset.Now, app.Name, path, "Retiro autorizado; pendiente de comprobación");
            Save(e);
            token.ThrowIfCancellationRequested();
            PreferredPaths.CheckDirectory(path);
            RuleStore.AssertAllowed(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(path).Any())
                throw new IOException("La carpeta cambió antes del retiro.");
            Directory.Delete(path, false);
            if (Directory.Exists(path))
                throw new IOException("No se confirmó el retiro.");
            Save(e with
            {
                State = "Carpeta vacía retirada; 0 bytes de contenido"
            });
            return true;
        });
    }
    private static bool Shares(string? location, string path)
    {
        if (string.IsNullOrWhiteSpace(location) || !Path.IsPathFullyQualified(location))
            return false;
        var other = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
        return string.Equals(other, path, StringComparison.OrdinalIgnoreCase) || other.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || path.StartsWith(other + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
