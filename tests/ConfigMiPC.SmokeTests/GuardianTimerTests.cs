using System.Collections.Concurrent;

using ConfigMiPC.Modules;
internal static class GuardianTimerTests
{
    private sealed class TestContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> queue = new();
        internal int Pending => queue.Count;
        public override void Post(SendOrPostCallback d, object? state) => queue.Enqueue((d, state));
        internal void Dispatch()
        {
            if (queue.TryDequeue(out var work))
                work.Callback(work.State);
        }
    }

    internal static void Run(Action<bool, string> assert)
    {
        var context = new TestContext();
        int owner = Environment.CurrentManagedThreadId, calls = 0, thread = -1;
        using var timer = new GuardianCycleTimer(context, () =>
        {
            thread = Environment.CurrentManagedThreadId;
            calls++;
            return Task.CompletedTask;
        }, 20);
        timer.Start();
        assert(SpinWait.SpinUntil(() => context.Pending > 0, 3000), "Guardian: temporizador publica un ciclo");
        Thread.Sleep(100);
        assert(context.Pending == 1 && calls == 0, "Guardian: ciclos pendientes se agrupan sin ejecutar fuera del contexto");
        context.Dispatch();
        assert(calls == 1 && thread == owner, "Guardian: ciclo ejecutado en hilo propietario");
        timer.Interval = 30;
        assert(timer.Interval == 30, "Guardian: cambio de intervalo");
        assert(SpinWait.SpinUntil(() => context.Pending > 0, 3000), "Guardian: nuevo ciclo programado");
        timer.Dispose();
        context.Dispatch();
        assert(calls == 1, "Guardian: no ejecuta un ciclo pendiente tras Dispose");
    }
}
