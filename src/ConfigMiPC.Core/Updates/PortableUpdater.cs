using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record PreparedUpdate(string Executable, string Target, string Hash);
internal static class PortableUpdater
{
    internal static bool HashValid(string value) => Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
    internal static string ReadManifest(string manifest)
    {
        var m = Regex.Match(manifest.Trim(), @"\A([0-9a-fA-F]{64})[ \t]+ConfigMiPC\.exe\z");
        if (!m.Success)
            throw new IOException("Manifiesto del ejecutable inválido.");
        return m.Groups[1].Value;
    }
    private static void NoGuardianOrOtherProcess()
    {
        if (GuardianStore.Settings().Enabled)
            throw new IOException("Desactiva Guardian desde su módulo antes de actualizar; podrás reactivarlo después.");
        foreach (var p in Process.GetProcessesByName("ConfigMiPC"))
        {
            using (p)
            {
                if (p.Id != Environment.ProcessId && !p.HasExited)
                    throw new IOException("Otra instancia o Guardian sigue activo. Ciérralo antes de actualizar.");
            }
        }
    }
    private static string CurrentExe() => Environment.ProcessPath ?? throw new IOException("No se identificó la aplicación.");
    private static void ValidateTarget(string target)
    {
        BackupService.LocalPath(target);
        if (!string.Equals(Path.GetFileName(target), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Destino de actualización inválido: " + target + ". Abre el ConfigMiPC.exe principal, no un archivo temporal.");
        var dir = Path.GetDirectoryName(target)!;
        PreferredPaths.CheckDirectory(dir);
        if (File.Exists(Path.Combine(dir, "install.json")))
            throw new IOException("Instalación administrada por Git: usa Iniciar.cmd para actualizar.");
        if (new DriveInfo(Path.GetPathRoot(target)!).DriveFormat != "NTFS")
            throw new IOException("La actualización portable requiere NTFS.");
        if (!File.Exists(target) || (File.GetAttributes(target) & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0)
            throw new IOException("Ejecutable de destino no compatible.");
    }
    internal static async Task<PreparedUpdate> Prepare(ReleaseCheck release, IProgress<(long Done, long Total)>? progress, CancellationToken token, IProgress<string>? stages = null)
    {
        if (BuildChannel.IsDevelopment)
            throw new IOException(BuildChannel.UpdateMessage);
        if (!release.Different || !UpdateService.ValidTag(release.Tag) || !UpdateService.ValidDigest(release.Digest) || release.AssetBytes <= 0 || release.AssetBytes > 512L * 1048576)
            throw new IOException("Publicación no válida para actualizar.");
        NoGuardianOrOtherProcess();
        var target = CurrentExe();
        ValidateTarget(target);
        var dir = Path.GetDirectoryName(target)!;
        if (new DriveInfo(Path.GetPathRoot(target)!).AvailableFreeSpace < release.AssetBytes * 6 + 200L * 1048576)
            throw new IOException("Espacio insuficiente para descargar y conservar una versión anterior.");
        var stage = Path.Combine(dir, "ConfigMiPC-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        PreferredPaths.CheckDirectory(stage);
        var zip = Path.Combine(stage, "ConfigMiPC-win-x64.zip");
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            using var response = await client.GetAsync("https://github.com/jeffer91/configmipc/releases/download/" + release.Tag + "/ConfigMiPC-win-x64.zip", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var output = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
            byte[] buffer = new byte[131072];
            long bytes = 0;
            int n;
            while ((n = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                bytes += n;
                if (bytes > release.AssetBytes)
                    throw new IOException("La descarga excede el tamaño publicado.");
                await output.WriteAsync(buffer.AsMemory(0, n), timeout.Token);
                progress?.Report((bytes, release.AssetBytes));
            }
            await output.FlushAsync(timeout.Token);
        }
        var exe = Path.Combine(stage, "ConfigMiPC.exe");
        var digest = await Task.Run(() =>
        {
            stages?.Report("Verificando SHA-256 del paquete");
            UpdateService.Verify(zip, release, token);
            stages?.Report("Extrayendo nuevo ejecutable");
            using var archive = ZipFile.OpenRead(zip);
            var manifests = archive.Entries.Where(e => e.FullName == "SHA256.txt").ToArray();
            var binaries = archive.Entries.Where(e => e.FullName == "ConfigMiPC.exe").ToArray();
            if (manifests.Length != 1 || binaries.Length != 1 || manifests[0].Length > 1024 || binaries[0].Length <= 0 || binaries[0].Length > 512L * 1048576)
                throw new IOException("El ZIP no contiene un ejecutable portable único.");
            using var reader = new StreamReader(manifests[0].Open());
            var hash = ReadManifest(reader.ReadToEnd());
            using (var input = binaries[0].Open())
            using (var output = new FileStream(exe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[131072];
                long count = 0;
                int n;
                while ((n = input.Read(buffer)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    count += n;
                    if (count > binaries[0].Length)
                        throw new IOException("Extracción excede el tamaño anunciado.");
                    output.Write(buffer, 0, n);
                }
                output.Flush(true);
            }
            stages?.Report("Verificando SHA-256 del ejecutable");
            using var verified = File.OpenRead(exe);
            if (!string.Equals(CleanupService.Hash(verified, token), hash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("SHA-256 del ejecutable incorrecto.");
            return hash;
        }, token);
        token.ThrowIfCancellationRequested();
        NoGuardianOrOtherProcess();
        return new(exe, target, digest);
    }
    internal static void StartHelper(PreparedUpdate update)
    {
        NoGuardianOrOtherProcess();
        ValidateTarget(update.Target);
        var psi = new ProcessStartInfo(update.Executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(update.Executable)! };
        foreach (var arg in new[] { "--apply-update", Environment.ProcessId.ToString(), update.Target, update.Hash })
            psi.ArgumentList.Add(arg);
        psi.Environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = Path.Combine(Path.GetDirectoryName(update.Target)!, ".bundle-cache");
        using var p = Process.Start(psi) ?? throw new IOException("No se pudo iniciar el actualizador.");
    }
    // Runs in the verified new executable, outside the old application's UI mutex.
    internal static void Apply(string[] args)
    {
        if (args.Length != 4 || args[0] != "--apply-update" || !int.TryParse(args[1], out var pid) || pid <= 0 || pid == Environment.ProcessId || !HashValid(args[3]))
            throw new IOException("Solicitud de actualización inválida.");
        var target = args[2];
        var exe = CurrentExe();
        ValidateTarget(target);
        var dir = Path.GetDirectoryName(target)!;
        var stage = Path.GetDirectoryName(exe)!;
        if (!string.Equals(Path.GetDirectoryName(stage), dir, StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(Path.GetFileName(stage), @"\AConfigMiPC-update-[0-9a-f]{32}\z"))
            throw new IOException("Carpeta de preparación no reconocida.");
        PreferredPaths.CheckDirectory(stage);
        using (var input = File.OpenRead(exe))
        {
            if (!string.Equals(CleanupService.Hash(input, CancellationToken.None), args[3], StringComparison.OrdinalIgnoreCase))
                throw new IOException("Cambió el ejecutable preparado.");
        }
        try
        {
            using var old = Process.GetProcessById(pid);
            if (!old.WaitForExit(30000))
                throw new IOException("La aplicación anterior no se cerró; no se modificó.");
        }
        catch (ArgumentException) { } // process already exited
        var backup = Path.Combine(dir, "ConfigMiPC.previous-" + Guid.NewGuid().ToString("N") + ".exe");
        var temporary = Path.Combine(dir, "ConfigMiPC.new-" + Guid.NewGuid().ToString("N") + ".exe");
        bool replaced = false;
        try
        {
            using (var lease = OperationGate.Enter())
            {
                NoGuardianOrOtherProcess();
                ValidateTarget(target);
                // Validate all screens on this machine before replacing the working binary.
                var testInfo = new ProcessStartInfo(exe) { UseShellExecute = false };
                testInfo.ArgumentList.Add("--verify-ui");
                using (var test = Process.Start(testInfo) ?? throw new IOException("No se inició la prueba previa."))
                {
                    if (!test.WaitForExit(120000))
                    {
                        test.Kill();
                        test.WaitForExit();
                        throw new IOException("La prueba previa excedió su límite.");
                    }
                    if (test.ExitCode != 0)
                        throw new IOException("La nueva versión no superó la prueba de navegación.");
                }
                NoGuardianOrOtherProcess();
                ValidateTarget(target);
                File.Copy(exe, temporary, false);
                using (var check = File.OpenRead(temporary))
                {
                    if (!string.Equals(CleanupService.Hash(check, CancellationToken.None), args[3], StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Copia de actualización no válida.");
                }
                File.Replace(temporary, target, backup, true);
                replaced = true;
                using (var canonical = File.OpenRead(target))
                {
                    if (!string.Equals(CleanupService.Hash(canonical, CancellationToken.None), args[3], StringComparison.OrdinalIgnoreCase))
                        throw new IOException("El ejecutable principal no coincide con la actualización.");
                }
                // The accompanying manifest is informational for manual verification.
                // Replace it only after the binary has been replaced, and retain the old executable.
                var manifest = Path.Combine(dir, "SHA256.txt");
                var freshManifest = Path.Combine(dir, "ConfigMiPC-hash-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(freshManifest, args[3] + "  ConfigMiPC.exe" + Environment.NewLine);
                    File.Move(freshManifest, manifest, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            using var launched = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = dir, Arguments = "--updated" }) ?? throw new IOException("No se inició la nueva versión.");
            if (launched.WaitForExit(3000) && launched.ExitCode != 0)
                throw new IOException("La nueva versión terminó con error.");
            // Keep the prior executable and staged verified package. Never delete personal files.
        }
        catch
        {
            if (replaced && File.Exists(backup))
            {
                using var lease = OperationGate.Enter();
                NoGuardianOrOtherProcess();
                File.Replace(backup, target, Path.Combine(dir, "ConfigMiPC.failed-" + Guid.NewGuid().ToString("N") + ".exe"), true);
                using var previous = File.OpenRead(target);
                var previousHash = CleanupService.Hash(previous, CancellationToken.None);
                try
                {
                    File.WriteAllText(Path.Combine(dir, "SHA256.txt"), previousHash + "  ConfigMiPC.exe" + Environment.NewLine);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
