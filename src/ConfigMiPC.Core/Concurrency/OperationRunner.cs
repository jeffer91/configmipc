using ConfigMiPC.Modules;

namespace ConfigMiPC.Core;

// Owns the foreground reservation, operation lease, cancellation and journal.
// The UI supplies only text/progress callbacks and the operation to execute.
internal sealed class OperationRunner
{
    internal CancellationTokenSource? Current { get; private set; }
    internal bool IsActive => Current is not null;

    internal CancellationTokenSource Begin()
    {
        if (IsActive)
            throw new InvalidOperationException("Hay una operación activa. No se inició otra.");
        Current = new CancellationTokenSource();
        return Current;
    }

    internal void End(CancellationTokenSource source)
    {
        if (ReferenceEquals(Current, source))
            Current = null;
    }

    internal async Task RunAsync(string label, Func<CancellationToken, Task> operation, CancellationToken token,
        bool deferDuringGaming, Action onAcquired, Func<string> readStatus, Action<string> writeStatus,
        string? folder = null, LocalDatabase? database = null)
    {
        IDisposable? reservation = null, lease = null;
        OperationRecord? record = null;
        string outcome = "Revisión necesaria";
        try
        {
            reservation = OperationCoordinator.TryBeginUser(folder);
            if (reservation is null)
                throw new IOException("Otra solicitud del usuario está activa.");
            record = OperationJournal.Begin(label, database);
            lease = await OperationCoordinator.AcquireUser(token, TimeSpan.FromSeconds(45), folder);
            token.ThrowIfCancellationRequested();
            if (deferDuringGaming && GamingSession.KnownGameOrRecordingRunning())
            {
                writeStatus("Aplazado mientras hay un juego conocido u OBS activo.");
                outcome = "Aplazada";
                return;
            }
            OperationJournal.Set(record.Id, "En ejecución", "Turno adquirido; resultado aún no confirmado.", database);
            onAcquired();
            await operation(token);
            outcome = token.IsCancellationRequested ? "Cancelación solicitada" : "Finalizada; revisar resultado";
            if (token.IsCancellationRequested)
                writeStatus("Cancelación solicitada. Revisa los resultados y los registros antes de reintentar.");
            else if (readStatus() == label)
                writeStatus("Operación finalizada. Revisa el resultado.");
        }
        catch (OperationCanceledException) { outcome = "Interrumpida";
            writeStatus("Operación cancelada; comprueba si quedaron cambios o resultados parciales."); }
        catch (TimeoutException ex) { outcome = "Aplazada"; writeStatus(ex.Message); }
        catch (Exception ex) { outcome = "Revisión necesaria"; writeStatus("Operación no completada: " + ex.Message); }
        finally
        {
            try
            {
                if (record is not null)
                    OperationJournal.Set(record.Id, outcome, readStatus(), database);
            }
            catch (Exception ex) { writeStatus(readStatus() + " · Registro no confirmado: " + ex.Message); }
            finally { lease?.Dispose(); reservation?.Dispose(); }
        }
    }
}
