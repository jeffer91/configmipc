using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record KnownRoute(string Name, string Label, string DestinationName, Guid Id);
internal static class DownloadService
{
    internal static readonly KnownRoute[] Routes = [
        new("Downloads","Descargas","Descargas",new("374DE290-123F-4565-9164-39C4925E467B")),
        new("Desktop","Escritorio","Escritorio",new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")),
        new("Documents","Documentos","Documentos",new("FDD39AD0-238F-46AF-ADB4-6C85480369C7")),
        new("Pictures","Imágenes","Imagenes",new("33E28130-4E1E-4676-835A-98395C3BC3BB")),
        new("Music","Música","Musica",new("4BD8D571-6D19-48D3-BE97-422220080E43")),
        new("Videos","Videos","Videos",new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"))
    ];
    internal static KnownRoute Route(string name) => Routes.SingleOrDefault(r => r.Name == name) ?? throw new IOException("Carpeta de Windows no admitida.");
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHSetKnownFolderPath(ref Guid id, uint flags, IntPtr token, string path);
    internal static string Current(string name = "Downloads")
    {
        var id = Route(name).Id;
        var hr = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p);
        try
        {
            Marshal.ThrowExceptionForHR(hr);
            return Marshal.PtrToStringUni(p) ?? throw new IOException("Ruta no disponible.");
        }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
    }
    internal sealed record RouteResult(string Folder, string Path, string State, bool Verified);
    internal static RouteResult Verify(KnownRoute route)
    {
        var path = Current(route.Name);
        var target = PreferredPaths.Target();
        var dest = Path.Combine(target.Root, route.DestinationName);
        if (!Same(path, dest))
            return new(route.Label, path, "Pendiente de redirección", false);
        PreferredPaths.CheckDirectory(path);
        var volume = MigrationNative.VolumeId(target.Root);
        var probe = Path.Combine(path, ".configmipc-test-" + Guid.NewGuid().ToString("N") + ".tmp");
        var data = Guid.NewGuid().ToByteArray();
        // DeleteOnClose removes only the file created by this exclusive handle.
        using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose))
        {
            stream.Write(data);
            stream.Flush(true);
            stream.Position = 0;
            var read = new byte[data.Length];
            stream.ReadExactly(read);
            if (!data.SequenceEqual(read) || !Same(Current(route.Name), path) || !Same(MigrationNative.VolumeId(target.Root), volume))
                throw new IOException("La prueba de lectura o identidad de ruta no coincide.");
        }
        if (File.Exists(probe))
            throw new IOException("No se confirmó el retiro del archivo temporal.");
        return new(route.Label, path, "Ruta, escritura, lectura y retiro comprobados", true);
    }
    internal static RouteResult[] ProcessAll(bool redirect, CancellationToken token, IProgress<(int Done, int Total, string Stage)>? progress = null)
    {
        var target = PreferredPaths.Target();
        var volume = MigrationNative.VolumeId(target.Root);
        var results = new List<RouteResult>();
        foreach (var route in Routes)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report((results.Count, Routes.Length, route.Label));
            try
            {
                var currentTarget = PreferredPaths.Target();
                if (!Same(currentTarget.Root, target.Root) || !Same(MigrationNative.VolumeId(target.Root), volume))
                    throw new IOException("Cambió la unidad preferida.");
                var old = Current(route.Name);
                var dest = Path.Combine(target.Root, route.DestinationName);
                if (redirect && !Same(old, dest))
                    RedirectKeepingFiles(old, dest, route.Name);
                var result = Verify(route);
                if (result.Verified)
                {
                    try
                    {
                        DestinationVerification.Remember("folder:" + route.Name, dest);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { result = result with { State = result.State + "; referencia no guardada: " + ex.Message }; }
                }
                results.Add(result);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { results.Add(new(route.Label, "", "Revisar: " + ex.Message, false)); }
            progress?.Report((results.Count, Routes.Length, route.Label));
        }
        var report = Path.Combine(LocalDatabase.DataFolder, "folder-verification.json");
        var temp = report + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new
        {
            Date = DateTimeOffset.Now,
            Volume = volume,
            Results = results
        }));
        File.Move(temp, report, true);
        return results.ToArray();
    }
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static void Empty(string path)
    {
        PreferredPaths.CheckDirectory(path);
        // A default Desktop may contain a harmless desktop.ini, but do not
        // discard or ignore any existing item. Use Windows Location UI instead.
        if (Directory.EnumerateFileSystemEntries(path).Any())
            throw new IOException("Carpeta no vacía: " + path + ". Usa Propiedades > Ubicación después de respaldar.");
    }
    private static void Set(string name, string path)
    {
        var id = Route(name).Id;
        Marshal.ThrowExceptionForHR(SHSetKnownFolderPath(ref id, 0, IntPtr.Zero, path));
        if (!Same(Current(name), path))
            throw new IOException("No se verificó la ubicación resultante.");
    }
    internal static void RestoreEmpty(string expectedCurrent, string previous, string name = "Downloads", string? volume = null, bool preserveContents = false)
    {
        var route = Route(name);
        if (!Same(Current(name), expectedCurrent))
            throw new IOException("La ubicación cambió desde la operación original.");
        BackupService.LocalPath(previous);
        BackupService.LocalPath(expectedCurrent);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Same(previous, Path.Combine(profile, route.Name)) || !AuditService.AllowedPath(previous, profile))
            throw new IOException("La ubicación anterior requiere recuperación manual.");
        var root = Path.GetPathRoot(expectedCurrent)!;
        if (volume is null || !Same(MigrationNative.VolumeId(root), volume))
            throw new IOException("No se ha podido acreditar la identidad del destino anterior; recuperación manual.");
        if (!Same(expectedCurrent, Path.Combine(root, route.DestinationName)))
            throw new IOException("Destino anterior no reconocido.");
        if (preserveContents)
        {
            PreferredPaths.CheckDirectory(previous);
            PreferredPaths.CheckDirectory(expectedCurrent);
        }
        else
        {
            Empty(previous);
            Empty(expectedCurrent);
        }
        if (!Same(Current(name), expectedCurrent) || !Same(MigrationNative.VolumeId(root), volume))
            throw new IOException("La ubicación o volumen cambió.");
        Set(name, previous);
    }
    internal static string Destination(string name = "Downloads") => Path.Combine(PreferredPaths.Target().Root, Route(name).DestinationName);
    internal static void RedirectEmpty(string expectedOld, string expectedNew, string name = "Downloads") => Redirect(expectedOld, expectedNew, name, false);
    internal static void RedirectKeepingFiles(string expectedOld, string expectedNew, string name = "Downloads") => Redirect(expectedOld, expectedNew, name, true);
    private static void Redirect(string expectedOld, string expectedNew, string name, bool preserveContents)
    {
        var route = Route(name);
        var old = Current(name);
        var target = PreferredPaths.Target();
        var dest = Path.Combine(target.Root, route.DestinationName);
        if (!Same(old, expectedOld) || !Same(dest, expectedNew))
            throw new IOException("Las rutas cambiaron desde la vista previa.");
        if (Same(old, dest))
            return;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Same(old, Path.Combine(profile, route.Name)) || !AuditService.AllowedPath(old, profile))
            throw new IOException("Ubicación no convencional, sincronizada o no elegible. Usa la interfaz de Windows.");
        var volume = MigrationNative.VolumeId(target.Root);
        PreferredPaths.CheckDirectory(old);
        PreferredPaths.EnsureSafeDirectory(dest, target);
        PreferredPaths.CheckDirectory(dest);
        if (!preserveContents)
        {
            Empty(old);
            Empty(dest);
        }
        var local = Path.Combine(LocalDatabase.DataFolder, "download-history");
        Directory.CreateDirectory(local);
        var record = Path.Combine(local, Guid.NewGuid().ToString("N") + ".json");
        void Save(string state)
        {
            var temp = record + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, new
                {
                    Old = old,
                    New = dest,
                    Date = DateTimeOffset.Now,
                    State = state,
                    Variable = name,
                    Volume = volume
                });
                file.Flush(true);
            }
            File.Move(temp, record, true);
        }
        Save("Cambio solicitado");
        PreferredPaths.CheckDirectory(old);
        PreferredPaths.CheckDirectory(dest);
        if (!preserveContents)
        {
            Empty(old);
            Empty(dest);
        }
        if (!Same(Current(name), old) || !Same(MigrationNative.VolumeId(target.Root), volume))
            throw new IOException("Las carpetas o volumen cambiaron.");
        Set(name, dest);
        Save(preserveContents ? "Verificado; archivos conservados" : "Verificado");
    }
}
