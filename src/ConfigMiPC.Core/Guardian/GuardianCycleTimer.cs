namespace ConfigMiPC.Modules;

// A native managed timer schedules only one queued callback at a time.
// The owner context runs every cycle, preserving the STA and mutex ownership.
internal sealed class GuardianCycleTimer : IDisposable
{
    private readonly SynchronizationContext context;
    private readonly Func<Task> tick;
    private readonly System.Threading.Timer timer;
    private int interval, queued;
    private bool started;
    private volatile bool disposed;

    internal GuardianCycleTimer(SynchronizationContext context, Func<Task> tick, int interval)
    {
        this.context = context;
        this.tick = tick;
        this.interval = interval;
        timer = new System.Threading.Timer(Queue, null, Timeout.Infinite, Timeout.Infinite);
    }

    internal int Interval
    {
        get => interval;
        set
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            if (interval == value)
                return;
            interval = value;
            if (started && !disposed)
                timer.Change(interval, interval);
        }
    }

    internal void Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        started = true;
        timer.Change(interval, interval);
    }

    private void Queue(object? state)
    {
        if (disposed || Interlocked.Exchange(ref queued, 1) != 0)
            return;
        try
        {
            context.Post(async _ =>
            {
                Interlocked.Exchange(ref queued, 0);
                if (!disposed)
                    await tick();
            }, null);
        }
        catch (Exception) when (disposed)
        {
            Interlocked.Exchange(ref queued, 0);
        }
    }

    public void Dispose()
    {
        disposed = true;
        timer.Dispose();
    }
}
