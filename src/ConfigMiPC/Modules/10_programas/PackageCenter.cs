using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record PackageRow(string Name, string Id, string Source, string Version);
internal static class PackageCenter
{
    internal static string Source(string source) => source is "winget" or "msstore" ? source : throw new ArgumentException("Origen no permitido.");
    internal static string Key(string source, string id) => Source(source) + ":" + ProgramService.ValidateId(id).ToUpperInvariant();
    internal static bool Success(string output) => output.StartsWith("Código: 0\n", StringComparison.Ordinal);
    internal static bool Absent(string output) => output.StartsWith("Código: -1978335212\n", StringComparison.Ordinal);
    // WinGet emits human-readable tables. Truncated or ambiguous rows are never executable.
    internal static PackageRow[] Parse(string output, string source)
    {
        Source(source);
        if (!Success(output))
            return [];
        var rows = new List<PackageRow>();
        bool table = false;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim().Trim('\r');
            if (line.Length >= 5 && line.All(c => c == '-'))
            {
                table = true;
                continue;
            }
            if (!table)
                continue;
            var cols = Regex.Split(line, @"\s{2,}");
            if (cols.Length < 3 || cols[1].Contains('…') || cols[1].Contains("...") || !Regex.IsMatch(cols[1], @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z"))
                continue;
            if (source == "msstore" && !Regex.IsMatch(cols[1], @"\A[A-Z0-9]{12,14}\z", RegexOptions.IgnoreCase))
                continue;
            if (source == "winget" && !cols[1].Contains('.'))
                continue;
            if ((cols[^1] is "winget" or "msstore") && cols[^1] != source)
                continue;
            rows.Add(new(cols[0], cols[1], source, cols[2]));
        }
        return rows.DistinctBy(r => Key(r.Source, r.Id)).ToArray();
    }
    private static Task<string> Read(string source, CancellationToken token, params string[] args) => ProgramService.ReadCommand([.. args,
        "--source", Source(source), "--accept-source-agreements", "--disable-interactivity"], token);
    internal static Task<string> Search(string query, string source, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 200 || query.StartsWith("-"))
            throw new ArgumentException("Introduce un nombre válido.");
        return Read(source, token, "search", "--query", query, "--count", "50");
    }
    internal static Task<string> List(string source, bool upgrades, CancellationToken token) => upgrades ? Read(source, token, "list",
        "--upgrade-available") : Read(source, token, "list");
    internal static Task<string> Exact(ProgramEntry p, CancellationToken token) => Read(p.Source, token, "list", "--id",
        ProgramService.ValidateId(p.Id!), "--exact");
    internal static Task<string> Show(ProgramEntry p, CancellationToken token) => Read(p.Source, token, "show", "--id",
        ProgramService.ValidateId(p.Id!), "--exact");
    internal static ProgramService.Presence Detect(string output, ProgramEntry p) => ProgramService.InterpretList(output, p.Id!);
    internal static string[] Arguments(ProgramEntry p, bool upgrade, string? folder, bool silent = false)
    {
        var args = new List<string> { upgrade ? "upgrade" : "install", "--id", ProgramService.ValidateId(p.Id!), "--exact", "--source",
            Source(p.Source), "--accept-source-agreements", silent ? "--silent" : "--interactive", "--verbose-logs" };
        if (silent)
            args.Add("--disable-interactivity");
        if (!upgrade)
        {
            args.Add("--no-upgrade");
            if (p.Source == "winget" && folder is not null)
            {
                args.Add("--location");
                args.Add(folder);
            }
        }
        return args.ToArray();
    }
    internal sealed record Execution(int Code, string Log, bool Silent)
    {
        internal string Description => Describe(Code);
    }
    internal enum FailureAction
    {
        Continue, Ask, Stop
    }
    internal static bool SupportsSilent(ProgramEntry p) => p.Source == "winget" &&
        p.Id is ("7zip.7zip" or "Git.Git" or "Microsoft.VisualStudioCode" or "VideoLAN.VLC");
    internal static string Describe(int code)
    {
        var message = unchecked((uint)code) switch
        {
            0 => "Finalizó correctamente",
            0x800704C7 or 0x8A15010C or 0x80070642 or 1602 => "Operación cancelada; revisa permisos o instalador",
            0x80070005 => "Acceso denegado; revisa permisos",
            0x8A150041 => "Acuerdo de aplicación pendiente; usa modo interactivo",
            0x8A150101 or 0x8A150103 or 0x8A150111 => "Aplicación o archivo en uso",
            0x8A150102 or 0x80070652 or 1618 => "Otra instalación en curso",
            0x8A150105 or 0x80070070 => "Espacio insuficiente",
            0x8A150107 => "Sin conexión de red",
            0x8A150109 or 0x8A15010A or 0x8A15010B or 3010 or 1641 => "Reinicio necesario o iniciado",
            0x8A150113 => "Paquete incompatible con el sistema",
            0x8A150114 => "Actualización no admitida",
            _ => "WinGet o el instalador no terminó correctamente"
        };
        return $"{message} (0x{unchecked((uint)code):X8}, {code})";
    }
    internal static FailureAction ActionFor(int code) => unchecked((uint)code) switch
    {
        0x800704C7 or 0x8A15010C or 0x80070642 or 1602 => FailureAction.Ask,
        0x8A150041 or 0x8A150101 or 0x8A150103 or 0x8A150111 or 0x8A150113 or 0x8A150114 => FailureAction.Continue,
        _ => FailureAction.Stop
    };
    internal static string LogFolder => Path.Combine(LocalDatabase.DataFolder, "program-logs");
    internal static string WingetLogFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages",
        "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", "LocalState", "DiagOutputDir");
    private static async Task<string> Tail(StreamReader reader)
    {
        var buf = new char[4096];
        var sb = new StringBuilder();
        int n;
        while ((n = await reader.ReadAsync(buf.AsMemory())) > 0)
        {
            sb.Append(buf, 0, n);
            if (sb.Length > 65536)
                sb.Remove(0, sb.Length - 65536);
        }
        return sb.ToString();
    }
    internal static async Task<Execution> Execute(ProgramEntry p, bool upgrade, string? folder, bool preferSilent = false, bool secondaryTemporary = false)
    {
        if (!upgrade && p.Source == "winget")
        {
            var expected = ProgramService.ProposedFolder(p.Id!);
            if (!string.Equals(expected, folder, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Cambió el destino.");

        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
        if (!File.Exists(path))
            throw new IOException("WinGet no disponible.");
        var silent = preferSilent && SupportsSilent(p);
        var args = Arguments(p, upgrade, folder, silent);
        Directory.CreateDirectory(LogFolder);
        var log = Path.Combine(LogFolder, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(
            log,
            $"{DateTimeOffset.Now:O}\n" +
            $"Paquete: {p.Name} / {p.Id}\n" +
            $"Fuente: {p.Source}\n" +
            $"Modo: {(silent ? "silencioso" : "interactivo")}\n" +
            $"Destino solicitado: {folder ?? "administrado por el proveedor"}\n" +
            $"Argumentos: {string.Join(" | ", args)}\n" +
            $"Registro nativo: {WingetLogFolder}\n");
        var psi = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = silent, RedirectStandardOutput = silent,
            RedirectStandardError = silent };
        if (silent)
        {
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
        }
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        var temporary = InstallerTemporary.Apply(psi, secondaryTemporary, p.Source);
        File.AppendAllText(log, temporary is null ? "Temporales: entorno habitual del proveedor.\n" : "TEMP/TMP del proceso WinGet: " +
            temporary + "\nNo garantiza que el instalador respete las variables; se conservan los archivos.\n");
        using var process = Process.Start(psi) ?? throw new IOException("No se pudo iniciar WinGet. Registro: " + log);
        Task<string>? stdout = silent ? Tail(process.StandardOutput) : null, stderr = silent ? Tail(process.StandardError) : null;
        await process.WaitForExitAsync();
        var code = process.ExitCode;
        File.AppendAllText(log, $"\n{DateTimeOffset.Now:O}\n{Describe(code)}\n");
        if (silent)
        {
            try
            {
                File.AppendAllText(log, "\nSalida:\n" + await stdout!.WaitAsync(TimeSpan.FromSeconds(5)) + "\nErrores:\n" +
                    await stderr!.WaitAsync(TimeSpan.FromSeconds(5)));
            }
            catch (TimeoutException) { throw new IOException("El instalador terminó pero la salida sigue abierta. Revisa antes de continuar. Registro: " +
                log); }
        }
        return new(code, log, silent);
    }
    internal static string Location(ProgramEntry p, CancellationToken token)
    {
        // ARP names are hints, not proof of the location of every component.
        var matches = GuardianInventory.Read(token).Where(x => string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(x.Location)).Select(x => x.Location).Distinct().ToArray();
        return matches.Length == 1 ? "Ubicación declarada: " + matches[0] : "Ubicación no confirmada";
    }
    internal static async Task<string> StoreVolume(CancellationToken token, string? setRoot = null)
    {
        var script = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; ";
        if (setRoot is not null)
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory)!;
            if (!string.Equals(root, setRoot, StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(setRoot, @"\A[A-Za-z]:\\\z"))
                throw new IOException("Unidad preferida inválida.");
            var volume = MigrationNative.VolumeId(root);
            // Existing registered package volumes only; Windows Settings creates a missing volume.
            script += "$v=Get-AppxVolume | Where-Object { $_.PackageStorePath -and $_.PackageStorePath.StartsWith('" + setRoot +
                "',[StringComparison]::OrdinalIgnoreCase) -and -not $_.IsOffline }; " +
                "if (@($v).Count -ne 1) { throw 'Configura primero la unidad en Almacenamiento de Windows' }; " +
                "Set-AppxDefaultVolume -Volume $v; "
            if (MigrationNative.VolumeId(root) != volume)
                throw new IOException("Cambió la unidad.");
        }
        script += "(Get-AppxDefaultVolume).PackageStorePath";
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0",
            "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new IOException("No se pudo consultar Appx.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        try
        {
            await p.WaitForExitAsync(timeout.Token);
            var value = (await stdout.WaitAsync(timeout.Token)).Trim();
            var error = await stderr.WaitAsync(timeout.Token);
            if (p.ExitCode != 0 || !Path.IsPathFullyQualified(value))
                throw new IOException("Volumen Store no confirmado: " + error);
            return value;
        }
        catch (OperationCanceledException) { try { if (!p.HasExited) p.Kill(true); } catch { } if (token.IsCancellationRequested) throw;
            throw new TimeoutException("La consulta Appx excedió 20 segundos; revisa Almacenamiento de Windows."); }
    }
}
