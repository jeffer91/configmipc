using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
namespace ConfigMiPC.Modules;

// La app no tiene permisos de administrador. Esta parte sí: se abre un momento, trabaja, cuenta cada paso y se cierra.
internal static class BrakeWorker
{
    internal const string Argument = "--freno", UndoWord = "quitar";
    private const string Step = "paso|", End = "fin|", Fail = "fallo|";

    // Lado con permiso.
    internal static int Work(string pipe, string? word)
    {
        using var stop = new CancellationTokenSource();
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
        client.Connect(15000);
        using var writer = new StreamWriter(client) { AutoFlush = true };
        // Si cierran la ventana, se para y se deja todo como estaba.
        void Send(string line)
        {
            try { writer.WriteLine(line); }
            catch (IOException) { stop.Cancel(); }
        }
        try
        {
            if (word == UndoWord)
            {
                PawnIo.Uninstall();
                Send(End);
                return 0;
            }
            var result = BrakeFix.Run([new PawnIo(), new OwnDriver()], () => CpuTest.Measure(stop.Token), text => Send(Step + text), word, 2000, stop.Token);
            Send(End + JsonSerializer.Serialize(result));
            return 0;
        }
        catch (OperationCanceledException) { return 2; }
        catch (Exception ex)
        {
            Send(Fail + ex.Message.ReplaceLineEndings(" "));
            return 1;
        }
    }
    // Lado de la ventana. Windows muestra su pregunta de permiso.
    internal static async Task<BrakeFixResult?> Ask(string? word, Action<string> say, CancellationToken token)
    {
        var name = "ConfigMiPC-freno-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ConfigMiPC.exe")) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        if (string.Equals(Path.GetFileName(Environment.ProcessPath), "ConfigMiPC.exe", StringComparison.OrdinalIgnoreCase))
            start.FileName = Environment.ProcessPath!;
        start.ArgumentList.Add(Argument);
        start.ArgumentList.Add(name);
        if (word is not null)
            start.ArgumentList.Add(word);
        Process process;
        try { process = await Task.Run(() => Process.Start(start), token) ?? throw new IOException("Windows no abrió la prueba."); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new IOException("No diste el permiso de administrador. No cambié nada."); }
        using (process)
        {
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                wait.CancelAfter(20000);
                try { await server.WaitForConnectionAsync(wait.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("La prueba no respondió. No cambié nada."); }
            }
            using var reader = new StreamReader(server);
            while (await reader.ReadLineAsync(token) is { } line)
            {
                if (line.StartsWith(Step, StringComparison.Ordinal))
                    say(line[Step.Length..]);
                else if (line.StartsWith(Fail, StringComparison.Ordinal))
                    throw new IOException(line[Fail.Length..]);
                else if (line.StartsWith(End, StringComparison.Ordinal))
                    return line.Length > End.Length ? JsonSerializer.Deserialize<BrakeFixResult>(line[End.Length..]) : null;
            }
            throw new IOException("La prueba se cortó. Si algo quedó raro, reinicia la laptop.");
        }
    }
}
