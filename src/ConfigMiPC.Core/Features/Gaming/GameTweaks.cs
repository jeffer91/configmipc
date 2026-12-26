using System.IO;

using ConfigMiPC.Core;

using Microsoft.Win32;
namespace ConfigMiPC.Modules;

internal sealed record GameTweak(string Id, string Folder, string Name, string? Before, string After, bool Number);
// Tres ajustes de Windows para jugar, los mismos que hay en Configuración. Se guarda el valor anterior y se puede devolver.
internal sealed class GameTweaks(IOptimizationStore store, string prefix = "")
{
    internal const string Gpu = "gpu:", Recording = "grabacion", Mode = "modo-juego";
    private const string Key = "game-tweaks", GpuFolder = @"Software\Microsoft\DirectX\UserGpuPreferences",
        RecordingFolder = @"Software\Microsoft\Windows\CurrentVersion\GameDVR", ModeFolder = @"Software\Microsoft\GameBar";
    internal static GameTweaks Default { get; } = new(new LocalOptimizationStore(LocalDatabase.Default, true));

    internal GameTweak[] Journal() => store.Read<GameTweak[]>(Key) ?? [];
    private string? Read(string folder, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(prefix + folder);
        return key?.GetValue(name)?.ToString();
    }
    private void Write(GameTweak tweak, string? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(prefix + tweak.Folder);
        if (value is null)
            key.DeleteValue(tweak.Name, false);
        else if (tweak.Number)
            key.SetValue(tweak.Name, int.Parse(value), RegistryValueKind.DWord);
        else
            key.SetValue(tweak.Name, value, RegistryValueKind.String);
        if (Read(tweak.Folder, tweak.Name) != value)
            throw new IOException("Windows no confirmó el cambio.");
    }
    internal bool RecordsAlways => Read(RecordingFolder, "HistoricalCaptureEnabled") == "1";
    internal bool ModeOff => Read(ModeFolder, "AutoGameModeEnabled") == "0";
    internal bool UsesFastGpu(string executable) => Parts(Read(GpuFolder, executable)).Contains("GpuPreference=2", StringComparer.OrdinalIgnoreCase);
    private static string[] Parts(string? value) => (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    // Se conservan las demás preferencias del juego, como el HDR.
    internal static string WithFastGpu(string? value) => string.Concat(Parts(value).Where(p => !p.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase))
        .Append("GpuPreference=2").Select(p => p + ";"));

    internal void Apply(string id)
    {
        GameTweak tweak;
        if (id == Recording)
            tweak = new(id, RecordingFolder, "HistoricalCaptureEnabled", null, "0", true);
        else if (id == Mode)
            tweak = new(id, ModeFolder, "AutoGameModeEnabled", null, "1", true);
        else if (id.StartsWith(Gpu, StringComparison.Ordinal) && Path.IsPathFullyQualified(id[Gpu.Length..]))
            tweak = new(id, GpuFolder, id[Gpu.Length..], null, WithFastGpu(Read(GpuFolder, id[Gpu.Length..])), false);
        else
            throw new InvalidOperationException("Ajuste no admitido.");
        tweak = tweak with { Before = Read(tweak.Folder, tweak.Name) };
        if (tweak.Before == tweak.After)
            return;
        // El valor anterior queda guardado antes de cambiar nada.
        store.Write(Key, Journal().Where(t => t.Id != id).Prepend(tweak).ToArray());
        Write(tweak, tweak.After);
        store.History("Ajustes para jugar", tweak.Name + ": cambiado con tu permiso.");
    }
    internal void Restore(string id)
    {
        if (Journal().FirstOrDefault(t => t.Id == id) is not { } tweak)
            return;
        // Si tú lo cambiaste después, se respeta.
        if (Read(tweak.Folder, tweak.Name) == tweak.After)
            Write(tweak, tweak.Before);
        store.Write(Key, Journal().Where(t => t.Id != id).ToArray());
        store.History("Ajustes para jugar", tweak.Name + ": como estaba antes.");
    }
}
