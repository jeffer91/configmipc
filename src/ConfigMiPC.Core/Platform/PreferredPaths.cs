using System.IO;

using ConfigMiPC.Modules;
namespace ConfigMiPC.Core;

internal static class PreferredPaths
{
    internal static VolumeInfo Target()
    {
        var pref = PreferenceStore.Load() ?? throw new IOException("Selecciona una unidad secundaria en Configuración inicial.");
        if (pref.VolumeGuid is null)
            throw new IOException("Vuelve a guardar la unidad preferida para registrar su identidad completa.");
        return VolumeService.Read().FirstOrDefault(v => VolumeService.Matches(v, pref) && v.Format == "NTFS") ?? throw new IOException("La unidad preferida no está disponible, no es NTFS o tiene menos de 10 GB libres.");
    }
    internal static void CheckDirectory(string path)
    {
        var dir = new DirectoryInfo(path);
        while (dir is not null)
        {
            if (!dir.Exists || (dir.Attributes & (dir.Parent is null ? FileAttributes.ReparsePoint : FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | FileAttributes.Encrypted)) != 0)
                throw new IOException("Carpeta protegida, enlazada o inexistente: " + dir.FullName);
            dir = dir.Parent;
        }
    }
    internal static void EnsureSafeDirectory(string path, VolumeInfo target)
    {
        var current = Target();
        if (current.Root != target.Root || current.Serial != target.Serial || !string.Equals(Path.GetPathRoot(path), target.Root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Cambió la unidad preferida.");
        var volume = MigrationNative.VolumeId(target.Root);
        var missing = new Stack<string>();
        var d = new DirectoryInfo(path);
        while (!d.Exists)
        {
            missing.Push(d.FullName);
            d = d.Parent ?? throw new IOException("Ruta inválida.");
        }
        CheckDirectory(d.FullName);
        foreach (var p in missing)
        {
            if (MigrationNative.VolumeId(target.Root) != volume)
                throw new IOException("Cambió el volumen.");
            Directory.CreateDirectory(p);
            CheckDirectory(p);
        }
        CheckDirectory(path);
        if (MigrationNative.VolumeId(target.Root) != volume)
            throw new IOException("Cambió el volumen.");
    }
}
