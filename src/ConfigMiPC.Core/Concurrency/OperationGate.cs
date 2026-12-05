using System.IO;
namespace ConfigMiPC.Core;

// A per-user file lease works across processes and across await/thread boundaries.
// The OS releases the handle on process termination. Never delete the lock file.
internal static class OperationGate
{
    internal static IDisposable? TryEnter() => TryEnter(LocalDatabase.DataFolder);
    internal static IDisposable? TryEnter(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, "operation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { return null; }
    }
    internal static IDisposable Enter() => TryEnter() ?? throw new IOException("Otra operación de ConfigMiPC está activa. Reintenta cuando termine.");
}
