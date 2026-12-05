using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
namespace ConfigMiPC.Modules;

internal sealed record DiagnosticProvider(string Name, bool Ok, JsonElement[] Rows, string? Error = null);
internal static class DiagnosticProviders
{
    private const string Prefix = "CMPC:";
    internal static DiagnosticProvider? Parse(string? line)
    {
        if (line is null || !line.StartsWith(Prefix, StringComparison.Ordinal) || line.Length > 262144)
            return null;
        try
        {
            return JsonSerializer.Deserialize<DiagnosticProvider>(line[Prefix.Length..]);
        }
        catch (JsonException) { return null; }
    }
    // Stream complete results individually. A stalled provider cannot erase prior measurements.
    internal static async Task<DiagnosticProvider[]> Batch(string[] names, string queries, CancellationToken token, int seconds = 14)
    {
        var results = new ConcurrentDictionary<string, DiagnosticProvider>(StringComparer.Ordinal);
        var errors = new ConcurrentQueue<string>();
        string reason = "El proveedor no devolvió un resultado.";
        var script = """
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
[Console]::OutputEncoding=[System.Text.UTF8Encoding]::new($false)
function Check($name,[scriptblock]$query) {
  try { $r=[pscustomobject]@{Name=$name;Ok=$true;Rows=@(& $query);Error=$null} }
  catch { $r=[pscustomobject]@{Name=$name;Ok=$false;Rows=@();Error=$_.Exception.Message} }
  [Console]::WriteLine('CMPC:'+ (ConvertTo-Json -InputObject $r -Depth 5 -Compress))
  [Console]::Out.Flush()
}
""" + Environment.NewLine + queries;
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            psi.ArgumentList.Add(a);
        token.ThrowIfCancellationRequested();
        try
        {
            using var p = new Process { StartInfo = psi };
            var outputEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var errorEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            p.OutputDataReceived += (_, e) => { if (e.Data is null) { outputEnded.TrySetResult(true); return; } var r = Parse(e.Data); if (r is not null && names.Contains(r.Name, StringComparer.Ordinal) && r.Rows is not null) results[r.Name] = r; };
            p.ErrorDataReceived += (_, e) => { if (e.Data is null) errorEnded.TrySetResult(true); else if (errors.Count < 3) errors.Enqueue(e.Data[..Math.Min(e.Data.Length, 250)]); };
            if (!p.Start())
                throw new IOException("No se pudo iniciar PowerShell.");
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(seconds));
            try
            {
                await p.WaitForExitAsync(limit.Token);
                await Task.WhenAll(outputEnded.Task, errorEnded.Task).WaitAsync(limit.Token);
                if (p.ExitCode != 0)
                    reason = "Código PowerShell " + p.ExitCode + ".";
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!p.HasExited)
                        p.Kill(entireProcessTree: true);
                }
                catch { }
                try
                {
                    await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
                    await Task.WhenAll(outputEnded.Task, errorEnded.Task).WaitAsync(TimeSpan.FromSeconds(1));
                }
                catch { }
                token.ThrowIfCancellationRequested();
                reason = "Tiempo de consulta excedido (" + seconds + " s).";
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { reason = ex.Message; }
        if (errors.TryPeek(out var error))
            reason += " " + error;
        return names.Select(n => results.TryGetValue(n, out var r) ? r : new DiagnosticProvider(n, false, [], reason)).ToArray();
    }
}
