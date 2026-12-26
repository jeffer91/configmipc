using System.Runtime.InteropServices;
namespace ConfigMiPC.Core;

// Papelera del usuario actual en una unidad. Vaciarla siempre lo pide la interfaz después de confirmar.
internal static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Size;
        public long Bytes, Items;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string root, ref Info info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr window, string root, uint flags);
    internal static (long Bytes, long Items) Read(string root)
    {
        var info = new Info { Size = (uint)Marshal.SizeOf<Info>() };
        Marshal.ThrowExceptionForHR(SHQueryRecycleBinW(root, ref info));
        return (info.Bytes, info.Items);
    }
    // El Explorador exige un hilo STA; aquí se usa sin ventana.
    internal static void EmptyFromWorker(string root)
    {
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                Empty(root, IntPtr.Zero);
            }
            catch (Exception ex) { error = ex; }
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        worker.Join();
        if (error is not null)
            throw new System.IO.IOException(error.Message, error);
    }
    internal static void Empty(string root, IntPtr window)
    {
        if (Read(root).Items == 0)
            return;
        // 1 = sin segunda confirmación (ya se preguntó), 4 = sin sonido.
        Marshal.ThrowExceptionForHR(SHEmptyRecycleBinW(window, root, 1 | 4));
    }
}
