using System.IO;
using System.Text.Json;
namespace ConfigMiPC.Core;

internal static class PreferenceStore
{
    private static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
    private static string FilePath => Path.Combine(DirectoryPath, "target.json");
    internal static TargetPreference? Load()
    {
        if (!File.Exists(FilePath))
            return null;
        return JsonSerializer.Deserialize<TargetPreference>(File.ReadAllText(FilePath));
    }
    internal static void Save(TargetPreference preference)
    {
        Directory.CreateDirectory(DirectoryPath);
        var tmp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(preference));
            File.Move(tmp, FilePath, overwrite: true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
