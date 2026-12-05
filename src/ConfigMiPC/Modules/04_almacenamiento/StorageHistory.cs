using System.IO;
using System.Text.Json;
using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record StorageSample(DateTimeOffset Date, string Root, string Serial, long FreeBytes, long TotalBytes)
{
    public double FreeGB => Math.Round(FreeBytes / 1073741824d, 2);
}
internal static class StorageHistory
{
    private static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "storage-history.json");
    internal static StorageSample[] Load() => LocalDatabase.Default.Read<StorageSample[]>("storage-history", PathName) ?? [];
    internal static void Capture()
    {
        var old = Load();
        var now = DateTimeOffset.Now;
        var samples = VolumeService.Read().Where(v => v.Serial is not null).Select(v => new StorageSample(now, v.Root, v.Serial!, v.FreeBytes, v.TotalBytes));
        var next = old.Concat(samples).Where(s => s.Date >= now.AddDays(-90)).OrderByDescending(s => s.Date).Take(2000).ToArray();
        LocalDatabase.Default.Write("storage-history", next);
    }
}
