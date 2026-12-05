using System.Diagnostics;
using System.IO;
using System.Text;
namespace ConfigMiPC.Core;

internal static class WindowsQuery
{
    internal static Task<string> ReadPowerShell(string script, CancellationToken token, int seconds = 60)
    {
        var prefix = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false); ";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(prefix + script));
        return Run("WindowsPowerShell\\v1.0\\powershell.exe", ["-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", encoded], token, seconds, true);
    }
    internal static async Task<string> Run(string executable, string[] args, CancellationToken token, int seconds = 30, bool utf8 = false)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, executable)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (utf8)
        {
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
        }
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var process = Process.Start(psi) ?? throw new IOException("No se pudo iniciar la herramienta de Windows.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { } if (!token.IsCancellationRequested) throw new TimeoutException("Tiempo de consulta excedido."); throw; }
        var output = await stdout;
        var errors = await stderr;
        if (process.ExitCode != 0)
            throw new IOException($"Código {process.ExitCode}: {errors}\n{output}");
        return output + (string.IsNullOrWhiteSpace(errors) ? "" : "\nAvisos:\n" + errors);
    }
    internal static void Open(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
}
