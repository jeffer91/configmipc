using System.IO;

using ConfigMiPC.Core;

internal static class OperationRunnerTests
{
    internal static async Task Run(Action<bool, string> assert)
    {
        var folder = Path.Combine(Path.GetTempPath(), "ConfigMiPC-runner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var db = new LocalDatabase(Path.Combine(folder, "isolated.db"));
            var runner = new OperationRunner();
            string status = "Prueba";
            bool executed = false, acquired = false;
            using (var source = runner.Begin())
            {
                assert(runner.IsActive && runner.Current == source, "OperationRunner: reserva local activa");
                await runner.RunAsync("Prueba", token =>
                {
                    executed = true;
                    return Task.CompletedTask;
                }, source.Token, false, () => acquired = true, () => status, value => status = value, folder, db);
                runner.End(source);
            }
            assert(executed && acquired && !runner.IsActive, "OperationRunner: ejecución y liberación");
            assert(OperationJournal.Read(db).Single().State == "Finalizada; revisar resultado", "OperationRunner: diario final");
            using (var source = runner.Begin())
            {
                source.Cancel();
                await runner.RunAsync("Cancelada", token => throw new Exception("No debe ejecutarse"), source.Token,
                    false, () => { }, () => status, value => status = value, folder, db);
                runner.End(source);
            }
            assert(OperationJournal.Read(db).First().State == "Interrumpida", "OperationRunner: cancelación sin ejecutar");
            using var foreground = OperationCoordinator.TryBeginUser(folder);
            assert(foreground is not null, "OperationRunner: libera la reserva entre operaciones");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
