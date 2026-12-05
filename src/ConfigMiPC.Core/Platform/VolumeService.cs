using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace ConfigMiPC.Core;

public sealed record VolumeInfo(string Root, string Label, string Format, string? Serial, long TotalBytes, long FreeBytes, bool IsSystem)
{
    public double TotalGB => Math.Round(TotalBytes / 1073741824d, 2);
    public double FreeGB => Math.Round(FreeBytes / 1073741824d, 2);
    public double UsedPercent => TotalBytes > 0 ? Math.Round(100d * (TotalBytes - FreeBytes) / TotalBytes, 1) : 0;
    public bool Eligible => !IsSystem && !string.IsNullOrWhiteSpace(Serial) && FreeBytes >= 10L * 1073741824;
    public string Display => $"{Root} {Label} · {FreeGB:N2} GB libres";
}
public sealed record TargetPreference(string Root, string Serial, string? VolumeGuid = null);
internal static class VolumeService
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformation(string root, StringBuilder? name, uint nameSize, out uint serial, out uint maxComponent, out uint flags, StringBuilder? fileSystem, uint fsSize);
    internal static IReadOnlyList<VolumeInfo> Read()
    {
        var system = Path.GetPathRoot(Environment.SystemDirectory);
        var result = new List<VolumeInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                    continue;
                string? serial = GetVolumeInformation(drive.RootDirectory.FullName, null, 0, out var number, out _, out _, null, 0) ? number.ToString("X8") : null;
                result.Add(new VolumeInfo(drive.Name, drive.VolumeLabel, drive.DriveFormat, serial, drive.TotalSize, drive.AvailableFreeSpace,
                    string.Equals(drive.Name, system, StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* inaccessible volume: never select */ }
        }
        return result;
    }
    internal static bool Matches(VolumeInfo v, TargetPreference p) =>
        v.Eligible && string.Equals(v.Root, p.Root, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(v.Serial, p.Serial, StringComparison.OrdinalIgnoreCase) &&
        (p.VolumeGuid is null || string.Equals(Modules.MigrationNative.VolumeId(v.Root), p.VolumeGuid, StringComparison.OrdinalIgnoreCase));
}
