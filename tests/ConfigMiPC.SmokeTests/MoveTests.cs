using System.IO;

using ConfigMiPC.Core;
using ConfigMiPC.Modules;

// Traslado real de C a D con archivos desechables. La parte con discos solo se ejecuta en GitHub Actions.
internal static class MoveTests
{
    internal static void Run(Action<bool, string> assert)
    {
        const string me = @"C:\Users\me";
        assert(MigrationService.Destination(me + @"\Downloads\viaje\a.mp4", me, @"D:\", _ => false) == @"D:\Descargas\viaje\a.mp4" &&
            MigrationService.Destination(me + @"\Otra\a.pdf", me, @"D:\", _ => false) == @"D:\ConfigMiPC-Traslados\a.pdf" &&
            MigrationService.Destination(me + @"\Pictures\a.jpg", me, @"D:\", x => x is @"D:\Imagenes\a.jpg" or @"D:\Imagenes\a (2).jpg") == @"D:\Imagenes\a (3).jpg",
            "Mover: conserva nombre y carpeta, y no pisa archivos existentes");
        assert(MigrationService.Movable(".ZIP") && MigrationService.Movable(".mp4") && !MigrationService.Movable(".exe") && !MigrationService.Movable(".lnk"),
            "Mover: admite archivos personales y excluye programas");
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            return;
        var volume = VolumeService.Read().FirstOrDefault(v => v.Eligible && v.Format == "NTFS") ??
            throw new Exception("El equipo de CI no tiene una segunda unidad NTFS para probar el traslado.");
        var before = PreferenceStore.Load();
        var mark = "ConfigMiPC-prueba-" + Guid.NewGuid().ToString("N");
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", mark);
        var moved = Path.Combine(volume.Root, "Documentos", mark);
        string At(string name) => Path.Combine(folder, name);
        string To(string name) => Path.Combine(moved, name);
        try
        {
            PreferenceStore.Save(new(volume.Root, volume.Serial!, MigrationNative.VolumeId(volume.Root)));
            Directory.CreateDirectory(folder);
            var photo = new byte[3_000_000];
            Random.Shared.NextBytes(photo);
            File.WriteAllBytes(At("foto ñandú.jpg"), photo);
            File.WriteAllText(At("foto ñandú.jpg") + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(At("foto ñandú.jpg"), written);
            File.WriteAllText(At("nota.txt"), "hola");
            File.WriteAllBytes(At("vacio.txt"), []);
            File.WriteAllText(At("programa.exe"), "x");
            File.WriteAllText(At("lectura.txt"), "x");
            File.SetAttributes(At("lectura.txt"), FileAttributes.ReadOnly);
            var preview = MigrationService.PreviewMany(Directory.GetFiles(folder), CancellationToken.None);
            assert(preview.Plans.Length == 3 && preview.Skipped.Length == 2, "Mover: un archivo no admitido no cancela el resto · " +
                string.Join(" | ", preview.Skipped.Select(x => Path.GetFileName(x.Path) + ": " + x.Reason)));
            // Uno queda abierto por otra aplicación: se conserva y los demás continúan.
            MoveReport report;
            using (new FileStream(At("nota.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                report = MigrationService.MoveMany(preview.Plans, CancellationToken.None);
            assert(report is { Moved: 2, Cancelled: false } && report.Pending.Length == 1 && File.Exists(At("nota.txt")) && !File.Exists(To("nota.txt")),
                "Mover: archivo en uso se queda en su sitio y los demás se mueven");
            assert(!File.Exists(At("foto ñandú.jpg")) && File.ReadAllBytes(To("foto ñandú.jpg")).SequenceEqual(photo) &&
                File.GetLastWriteTimeUtc(To("foto ñandú.jpg")) == written && File.ReadAllText(To("foto ñandú.jpg") + ":Zone.Identifier").Contains("ZoneId=3") &&
                new FileInfo(To("vacio.txt")).Length == 0, "Mover: contenido, fecha y marca de Internet idénticos en D y original retirado de C");
            var record = MigrationService.Records().Single(x => x.Source == At("foto ñandú.jpg"));
            assert(record.Stage == "Traslado verificado", "Mover: registro terminado");
            using (var stopped = new CancellationTokenSource())
            {
                stopped.Cancel();
                var none = MigrationService.MoveMany([MigrationService.Preview(At("nota.txt"))], stopped.Token);
                assert(none is { Moved: 0, Cancelled: true } && File.Exists(At("nota.txt")) && !File.Exists(To("nota.txt")), "Mover: cancelar deja el original intacto");
            }
            MigrationService.Restore(record.Id, CancellationToken.None);
            assert(File.ReadAllBytes(At("foto ñandú.jpg")).SequenceEqual(photo) && File.GetLastWriteTimeUtc(At("foto ñandú.jpg")) == written &&
                File.ReadAllText(At("foto ñandú.jpg") + ":Zone.Identifier").Contains("ZoneId=3"), "Mover: se puede devolver a C sin cambios");
            var again = MigrationService.Preview(At("foto ñandú.jpg"));
            assert(again.Destination == To("foto ñandú (2).jpg"), "Mover: no sobrescribe la copia que ya está en D");
            // Limpieza: solo borra temporales antiguos y conserva los que están en uso.
            var temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
            string old = Path.Combine(temp, mark + "-viejo.tmp"), busy = Path.Combine(temp, mark + "-uso.tmp"), recent = Path.Combine(temp, mark + "-nuevo.tmp");
            foreach (var path in new[] { old, busy, recent })
                File.WriteAllText(path, path);
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30));
            File.SetLastWriteTimeUtc(busy, DateTime.UtcNow.AddDays(-30));
            var scan = CleanupService.Scan(CancellationToken.None).Files.Where(x => x.Path.Contains(mark)).ToArray();
            (int Removed, long Bytes, int Kept) cleaned;
            using (new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                cleaned = SafetyGate.Confirmed(() => CleanupService.RemoveTemps(scan, CancellationToken.None));
            assert(scan.Length == 2 && cleaned is { Removed: 1, Kept: 1 } && !File.Exists(old) && File.Exists(busy) && File.Exists(recent),
                "Limpiar: borra temporales viejos y conserva los recientes o en uso");
            File.Delete(busy);
            File.Delete(recent);
            var hidden = Directory.CreateDirectory(At("oculta"));
            hidden.Attributes |= FileAttributes.Hidden;
            bool refused = false;
            try
            {
                PreferredPaths.CheckDirectory(hidden.FullName);
            }
            catch (IOException) { refused = true; }
            hidden.Attributes = FileAttributes.Directory;
            hidden.Delete();
            assert(refused, "Carpetas: una oculta cualquiera sigue protegida");
            // Carpeta Descargas de Windows: cambiar a D, comprobar escritura y volver.
            var original = DownloadService.Current();
            var destination = DownloadService.Destination();
            DownloadService.RedirectKeepingFiles(original, destination);
            try
            {
                assert(DownloadService.Verify(DownloadService.Route("Downloads")).Verified, "Descargas: Windows guarda en D y se comprueba escribiendo");
            }
            finally { DownloadService.RestoreEmpty(destination, original, "Downloads", MigrationNative.VolumeId(volume.Root), true); }
            assert(string.Equals(DownloadService.Current(), original, StringComparison.OrdinalIgnoreCase), "Descargas: vuelve a su lugar anterior");
            var variable = CacheService.Current("npm");
            CacheService.Configure("npm", CacheService.Destination("npm"));
            assert(CacheService.Current("npm") == CacheService.Destination("npm"), "Cachés: npm usa D");
            Environment.SetEnvironmentVariable(CacheService.Variable("npm"), variable, EnvironmentVariableTarget.User);
            assert(RecycleBin.Read(Path.GetPathRoot(Environment.SystemDirectory)!) is { Bytes: >= 0, Items: >= 0 }, "Papelera: tamaño legible");
        }
        finally
        {
            foreach (var path in new[] { folder, moved }.Where(Directory.Exists))
            {
                foreach (var file in Directory.GetFiles(path))
                    File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(path, true);
            }
            var preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "target.json");
            if (before is null)
                File.Delete(preference);
            else
                PreferenceStore.Save(before);
        }
    }
}
