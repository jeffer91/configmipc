using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record ProgramLocationRow(GuardianApp App, string Location, string Unit, string Evidence, string Status, string Advice)
{
    public string Name => App.Name;
    public string Version => App.Version;
}
internal sealed record ProgramLocationSnapshot(DateTimeOffset Date, GuardianApp[] Apps);
internal static class ProgramLocations
{
    internal static ProgramLocationSnapshot? Last()
    {
        var manual = LocalDatabase.Default.Read<ProgramLocationSnapshot>("program-location-snapshot");
        var guardian = GuardianStore.State();
        return guardian.Apps is not null && guardian.LastInventory is DateTimeOffset date && (manual is null || date > manual.Date) ? new(date, guardian.Apps) : manual;
    }
    internal static ProgramLocationSnapshot Capture(CancellationToken token)
    {
        var result = new ProgramLocationSnapshot(DateTimeOffset.Now, GuardianInventory.Read(token));
        token.ThrowIfCancellationRequested();
        LocalDatabase.Default.Write("program-location-snapshot", result);
        return result;
    }
    internal static string? LocalPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        try
        {
            var path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || !Path.IsPathFullyQualified(path))
                return null;
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }
    internal static string? IconPath(string hint)
    {
        if (string.IsNullOrWhiteSpace(hint))
            return null;
        var comma = hint.LastIndexOf(',');
        if (comma >= 0 && int.TryParse(hint[(comma + 1)..], out _))
            hint = hint[..comma];
        var path = LocalPath(hint);
        return path is not null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }
    internal static ProgramLocationRow Describe(GuardianApp app, string system, string? target)
    {
        var folder = LocalPath(app.Location);
        var icon = IconPath(app.ExecutableHint);
        var path = folder ?? icon;
        var root = path is null ? null : Path.GetPathRoot(path);
        var iconRoot = icon is null ? null : Path.GetPathRoot(icon);
        if (root is null || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new(app, "Sin confirmar", "—", "Registro insuficiente", "Sin verificar", "Consulta la aplicación instalada y su configuración oficial.");
        if (folder is not null && iconRoot is not null && !string.Equals(root, iconRoot, StringComparison.OrdinalIgnoreCase))
            return new(app, folder + " | " + icon, root + " / " + iconRoot, "Instalación e icono en unidades distintas", "Ubicación mixta", "Revisar ambos componentes; no mover directamente.");
        var evidence = folder is not null ? "InstallLocation declarada; no prueba todos los componentes" : "DisplayIcon; indicio, no ejecutable confirmado";
        if (string.Equals(root, system, StringComparison.OrdinalIgnoreCase))
        {
            var windows = LocalPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var protectedPath = windows is not null && (string.Equals(path, windows, StringComparison.OrdinalIgnoreCase) || path.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase));
            return new(app, path, root, evidence, protectedPath ? "Protegido" : "Revisar C", protectedPath ? "Mantener componentes de Windows; usar herramientas oficiales." : target is null ? "Selecciona una unidad secundaria verificada." : "Consultar traslado oficial o reinstalación manual compatible en " + target + "; no mover carpetas de instalación.");
        }
        return new(app, path, root, evidence, string.Equals(root, target, StringComparison.OrdinalIgnoreCase) ? "En unidad preferida" : "Otra unidad", "Conservar si funciona; revisar datos y cachés que aún puedan estar en el sistema.");
    }
    internal static string PreferenceKey(ProgramLocationRow row) => row.App.Key + "|" + row.Version + "|" + row.Location;
}
