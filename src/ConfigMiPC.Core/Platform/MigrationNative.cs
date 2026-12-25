using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

using Microsoft.Win32.SafeHandles;
namespace ConfigMiPC.Modules;

internal static class MigrationNative
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StreamData
    {
        public long Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string Name;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint size, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeNameForVolumeMountPoint(string root, StringBuilder name, uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstStreamW(string path, int level, out StreamData data, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindNextStreamW(IntPtr handle, out StreamData data);
    [DllImport("kernel32.dll")]
    private static extern bool FindClose(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileTime(SafeFileHandle handle, ref long created, IntPtr access, ref long written);
    internal static string VolumeId(string root)
    {
        var b = new StringBuilder(128);
        if (!GetVolumeNameForVolumeMountPoint(root, b, (uint)b.Capacity))
            throw new Win32Exception();
        return b.ToString();
    }
    internal static FileStream OpenReadLocked(string path, bool delete = false)
    {
        // Exclusive against writes and renames, no reparse traversal at final component.
        var handle = CreateFile(path, 0x80000000u | (delete ? 0x10000u : 0u), 1, IntPtr.Zero, 3, 0x00200000u, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(err);
        }
        try
        {
            Check(handle, path);
            CheckStreams(path);
            return new FileStream(handle, FileAccess.Read, 131072, false);
        }
        catch { handle.Dispose(); throw; }
    }
    internal static string Check(SafeFileHandle handle, string expected)
    {
        if (!GetFileInformationByHandle(handle, out var info))
            throw new Win32Exception();
        const FileAttributes unsafeAttrs = FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Encrypted | FileAttributes.Offline | FileAttributes.SparseFile | FileAttributes.Compressed | FileAttributes.ReadOnly;
        if (((FileAttributes)info.Attributes & unsafeAttrs) != 0 || info.Links != 1)
            throw new IOException("Archivo protegido, especial o con enlaces físicos.");
        var b = new StringBuilder(32768);
        var n = GetFinalPathNameByHandle(handle, b, (uint)b.Capacity, 0);
        if (n == 0 || n >= b.Capacity)
            throw new IOException("No se pudo verificar la ruta real.");
        var actual = b.ToString();
        if (actual.StartsWith(@"\\?\", StringComparison.Ordinal))
            actual = actual[4..];
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Ruta real distinta de la autorizada.");
        return $"{info.VolumeSerial:X8}:{info.IndexHigh:X8}{info.IndexLow:X8}";
    }
    private const string ZoneStream = ":Zone.Identifier";
    internal static void CopyZone(string source, string destination)
    {
        byte[] mark;
        try
        {
            mark = File.ReadAllBytes(source + ZoneStream);
        }
        catch (FileNotFoundException) { return; }
        File.WriteAllBytes(destination + ZoneStream, mark);
        if (!File.ReadAllBytes(destination + ZoneStream).SequenceEqual(mark))
            throw new IOException("No se conservó la marca de descarga de Internet.");
    }
    private static void CheckStreams(string path)
    {
        var h = FindFirstStreamW(path, 0, out var data, 0);
        if (h == new IntPtr(-1))
            throw new Win32Exception();
        try
        {
            do
            {
                // Zone.Identifier es la marca normal de «descargado de Internet»; se conserva al mover.
                if (data.Name != "::$DATA" && !string.Equals(data.Name, ZoneStream + ":$DATA", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("El archivo tiene datos adjuntos especiales que se perderían al moverlo.");
            }
            while (FindNextStreamW(h, out data));
            if (Marshal.GetLastWin32Error() != 38)
                throw new Win32Exception();
        }
        finally { FindClose(h); }
    }
    internal static void CopyTimes(FileStream stream, DateTime created, DateTime modified)
    {
        long c = created.ToFileTimeUtc(), m = modified.ToFileTimeUtc();
        if (!SetFileTime(stream.SafeFileHandle, ref c, IntPtr.Zero, ref m))
            throw new Win32Exception();
    }
    internal static void MarkDelete(FileStream source)
    {
        byte disposition = 1; // FILE_DISPOSITION_INFO.DeleteFile
        if (!SetFileInformationByHandle(source.SafeFileHandle, 4, ref disposition, 1))
            throw new Win32Exception();
    }
}
