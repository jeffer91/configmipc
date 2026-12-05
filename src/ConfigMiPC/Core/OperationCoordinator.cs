using System.Diagnostics;
using System.IO;
namespace ConfigMiPC.Core;

// One exclusive foreground reservation gives user requests priority over background cycles.
// No permanent worker, no automatic replay of destructive operations.
internal static class OperationCoordinator
{
    private static FileStream? TryReserve(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, "foreground.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { return null; }
    }
    internal static IDisposable? TryBeginUser(string? folder = null) => TryReserve(folder ?? LocalDatabase.DataFolder);
    internal static bool UserWaiting(string? folder = null)
    {
        using var probe = TryReserve(folder ?? LocalDatabase.DataFolder);
        return probe is null;
    }
    internal static IDisposable? TryBeginBackground(string? folder = null)
    {
        folder ??= LocalDatabase.DataFolder;
        if (UserWaiting(folder))
            return null;
        var lease = OperationGate.TryEnter(folder);
        if (lease is null)
            return null;
        try
        {
            if (!UserWaiting(folder))
                return lease;
        }
        catch { lease.Dispose(); throw; }
        lease.Dispose();
        return null;
    }
    internal static async Task<IDisposable> AcquireUser(CancellationToken token, TimeSpan timeout, string? folder = null)
    {
        folder ??= LocalDatabase.DataFolder;
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var lease = OperationGate.TryEnter(folder);
            if (lease is not null)
                return lease;
            if (elapsed.Elapsed >= timeout)
                throw new TimeoutException("La operación anterior sigue activa; no se inició esta solicitud. Vuelve a revisar antes de autorizar.");
            await Task.Delay(250, token);
        }
    }
}
