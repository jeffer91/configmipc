using System.IO;
using System.Text;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record SetupEntry(string Name, string Path, string State);
internal static class SetupService
{
    internal static readonly string[] Folders = ["Documentos", "Descargas", "Escritorio", "Proyectos", "Videos", "Imagenes", "Musica", "Cache", "Respaldos", "ConfigMiPC", "ConfigMiPC-Traslados", "Programas", "Juegos", "Temporales"];
    private static readonly (string Name, string Url)[] Shortcuts = [
        ("Word","https://word.cloud.microsoft/"),("Excel","https://excel.cloud.microsoft/"),("ChatGPT","https://chatgpt.com/"),("Claude","https://claude.ai/"),("WhatsApp","https://web.whatsapp.com/")];
    internal static SetupEntry[] Preview()
    {
        var v = PreferredPaths.Target();
        return Folders.Select(name => new SetupEntry(name, Path.Combine(v.Root, name), Directory.Exists(Path.Combine(v.Root, name)) ? "Existe; verificar" : "Pendiente")).ToArray();
    }
    internal static SetupEntry[] Create(string expectedRoot, string expectedVolume, bool shortcuts, CancellationToken token)
    {
        var target = PreferredPaths.Target();
        if (target.Root != expectedRoot || MigrationNative.VolumeId(target.Root) != expectedVolume)
            throw new IOException("Cambió la unidad desde la vista previa.");
        var list = new List<SetupEntry>();
        foreach (var name in Folders)
        {
            token.ThrowIfCancellationRequested();
            if (MigrationNative.VolumeId(target.Root) != expectedVolume)
                throw new IOException("Cambió la unidad.");
            var path = Path.Combine(target.Root, name);
            try
            {
                PreferredPaths.EnsureSafeDirectory(path, target);
                list.Add(new(name, path, "Carpeta comprobada"));
            }
            catch (Exception ex) { list.Add(new(name, path, "No completada: " + ex.Message)); }
        }
        if (shortcuts)
        {
            var folder = Path.Combine(target.Root, "ConfigMiPC", "Accesos");
            PreferredPaths.EnsureSafeDirectory(folder, target);
            foreach (var (name, url) in Shortcuts)
            {
                token.ThrowIfCancellationRequested();
                if (MigrationNative.VolumeId(target.Root) != expectedVolume)
                    throw new IOException("Cambió la unidad.");
                var path = Path.Combine(folder, name + ".url");
                try
                {
                    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    var bytes = Encoding.ASCII.GetBytes("[InternetShortcut]\r\nURL=" + url + "\r\n");
                    stream.Write(bytes);
                    stream.Flush(true);
                    list.Add(new(name, path, "Acceso creado"));
                }
                catch (IOException) when (File.Exists(path)) { list.Add(new(name, path, "Existe; no sobrescrito")); }
            }
        }
        HistoryWriter.Add("Configuración inicial", target.Root, $"Carpetas y accesos: {list.Count(x => !x.State.StartsWith("No completada"))} resultados sin error registrado de {list.Count}");
        return list.ToArray();
    }
}
