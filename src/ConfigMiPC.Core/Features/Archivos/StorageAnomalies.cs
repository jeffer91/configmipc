using System.Diagnostics;
using System.IO;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record StorageEntry(string Path, bool Directory, bool Hidden, bool Linked);
internal sealed record StorageBaseline(DateTimeOffset Date, string Volume, string Root, StorageEntry[] Entries, bool Complete);
internal sealed record StorageFinding(DateTimeOffset Date, string Root, string Path, string Kind, string Detail);
internal sealed record StorageAnomalyReport(DateTimeOffset Date, StorageBaseline[] Scopes, StorageFinding[] Findings, string[] Notices);
internal sealed record StorageAnomalyState(StorageBaseline[] Baselines, StorageAnomalyReport? Report);
internal static class StorageAnomalies
{
    private const string Key = "storage-anomalies-v1";
    private static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static StorageAnomalyState Read() => LocalDatabase.Default.Read<StorageAnomalyState>(Key) ?? new([], null);
    internal static StorageAnomalyReport? Last() => Read().Report;
    internal static StorageFinding[] Compare(StorageBaseline current, StorageBaseline? previous)
    {
        if (previous is null || !current.Complete || !previous.Complete || !Equal(current.Volume, previous.Volume) || !Equal(current.Root, previous.Root) || current.Date <= previous.Date || current.Date - previous.Date > TimeSpan.FromDays(7))
            return [];
        var prior = previous.Entries.ToDictionary(x => x.Path, StringComparer.OrdinalIgnoreCase);
        var findings = new List<StorageFinding>();
        var newCount = 0;
        foreach (var entry in current.Entries)
        {
            if (!prior.TryGetValue(entry.Path, out var old))
            {
                newCount++;
                if (entry.Directory || entry.Hidden || entry.Linked)
                    findings.Add(new(current.Date, current.Root, entry.Path, entry.Linked ? "Enlace nuevo observado" : entry.Hidden ? "Elemento oculto nuevo observado" : "Carpeta nueva observada", "No estaba en la captura previa. Origen no determinado; no implica amenaza."));
            }
            else if (entry.Hidden && !old.Hidden || entry.Linked && !old.Linked)
                findings.Add(new(current.Date, current.Root, entry.Path, "Atributo cambiado", entry.Linked && !old.Linked ? "Ahora se observa un enlace; no seguirlo automáticamente." : "Ahora tiene atributo oculto; no implica amenaza."));
        }
        var ordered = findings.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToList();
        if (newCount >= 30)
            ordered.Insert(0, new(current.Date, current.Root, current.Root, "Acumulación observada", $"{newCount} elementos inmediatos no estaban en la captura previa. No mide tasa de escritura ni identifica responsable."));
        if (ordered.Count > 20)
        {
            var count = ordered.Count;
            ordered = ordered.Take(19).ToList();
            ordered.Add(new(current.Date, current.Root, current.Root, "Detalle limitado", $"{count - 19} observaciones adicionales no mostradas; revisa la carpeta."));
        }
        return ordered.ToArray();
    }
    internal static StorageAnomalyReport Capture(CancellationToken token, Func<bool>? shouldYield = null)
    {
        var system = VolumeService.Read().FirstOrDefault(v => v.IsSystem) ?? throw new IOException("Unidad del sistema no disponible.");
        var volume = MigrationNative.VolumeId(system.Root);
        var previous = Read();
        var roots = new[] { system.Root, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Path.GetTempPath() }
            .Select(ProgramLocations.LocalPath).OfType<string>().Where(p => Equal(Path.GetPathRoot(p), system.Root)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var clock = Stopwatch.StartNew();
        var captures = new List<StorageBaseline>();
        var findings = new List<StorageFinding>();
        var notices = new List<string>();
        var baselines = previous.Baselines.Where(x => Equal(x.Volume, volume) && roots.Contains(x.Root, StringComparer.OrdinalIgnoreCase)).ToDictionary(x => x.Root, StringComparer.OrdinalIgnoreCase);
        bool Stop() => clock.ElapsedMilliseconds >= 2000 || shouldYield?.Invoke() == true;
        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();
            if (Stop())
            {
                notices.Add("Revisión aplazada o presupuesto agotado; quedan alcances sin consultar.");
                break;
            }
            var entries = new List<StorageEntry>();
            bool complete = true;
            try
            {
                for (var dir = new DirectoryInfo(root); dir is not null; dir = dir.Parent)
                    if ((dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted)) != 0)
                        throw new IOException("Ruta enlazada o no disponible.");
                foreach (var path in Directory.EnumerateFileSystemEntries(root))
                {
                    token.ThrowIfCancellationRequested();
                    if (entries.Count >= 400 || Stop())
                    {
                        complete = false;
                        break;
                    }
                    var attr = File.GetAttributes(path);
                    entries.Add(new(path, (attr & FileAttributes.Directory) != 0, (attr & FileAttributes.Hidden) != 0, (attr & FileAttributes.ReparsePoint) != 0));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { complete = false; }
            var capture = new StorageBaseline(DateTimeOffset.Now, volume, root, entries.ToArray(), complete);
            captures.Add(capture);
            if (!complete)
            {
                notices.Add(root + ": lectura parcial; se conserva la referencia previa y no se emiten comparaciones.");
                continue;
            }
            baselines.TryGetValue(root, out var baseline);
            if (baseline is null || capture.Date - baseline.Date > TimeSpan.FromDays(7) || capture.Date <= baseline.Date)
                notices.Add(root + ": referencia establecida; aún no hay comparación válida.");
            else
                findings.AddRange(Compare(capture, baseline));
            baselines[root] = capture;
        }
        token.ThrowIfCancellationRequested();
        if (!Equal(volume, MigrationNative.VolumeId(system.Root)))
            throw new IOException("Cambió la identidad del volumen.");
        var report = new StorageAnomalyReport(DateTimeOffset.Now, captures.ToArray(), findings.ToArray(), notices.ToArray());
        LocalDatabase.Default.Write(Key, new StorageAnomalyState(baselines.Values.ToArray(), report));
        return report;
    }
}
