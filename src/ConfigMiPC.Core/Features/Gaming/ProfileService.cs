using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal sealed record UsageProfile(string Name, string? BeforePlan = null, string? AppliedPlan = null);
internal static class ProfileService
{
    internal static readonly string[] Names = ["Automático", "Trabajo", "Programación", "Gaming", "Multimedia", "Ahorro energético"];
    private static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC", "profile.json");
    internal static UsageProfile Load()
    {
        if (!File.Exists(FileName))
            return new("Automático");
        var p = JsonSerializer.Deserialize<UsageProfile>(File.ReadAllText(FileName)) ?? throw new IOException("Perfil no legible.");
        if (!Names.Contains(p.Name))
            throw new IOException("Perfil desconocido.");
        return p;
    }
    internal static void Save(UsageProfile p)
    {
        if (!Names.Contains(p.Name))
            throw new ArgumentException("Perfil inválido.");
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        var temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(s, p);
                s.Flush(true);
            }
            File.Move(temp, FileName, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    private static readonly Regex GuidPattern = new(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b");
    internal static Task<string> Plans(CancellationToken t) => WindowsQuery.Run("powercfg.exe", ["/list"], t);
    internal static async Task<string> Active(CancellationToken t)
    {
        var text = await WindowsQuery.Run("powercfg.exe", ["/getactivescheme"], t);
        var m = GuidPattern.Match(text);
        if (!m.Success)
            throw new IOException("No se pudo identificar el plan activo.");
        return Guid.Parse(m.Value).ToString();
    }
    private static async Task ValidatePlan(string id, CancellationToken t)
    {
        if (!Guid.TryParseExact(id, "D", out _))
            throw new IOException("GUID inválido.");
        var plans = await Plans(t);
        if (!GuidPattern.Matches(plans).Cast<Match>().Any(m => string.Equals(m.Value, id, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Plan no disponible.");
    }
    private static async Task SetExisting(string id, CancellationToken t)
    {
        await ValidatePlan(id, t);
        t.ThrowIfCancellationRequested();
        await WindowsQuery.Run("powercfg.exe", ["/setactive", id], CancellationToken.None);
        if (await Active(CancellationToken.None) != id)
            throw new IOException("El plan activo no coincide.");
    }
    internal static Task SetGamingPlan(string id, CancellationToken t) => SetExisting(id, t);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    internal static async Task Apply(string name, string? plan, CancellationToken t)
    {
        if (!Names.Contains(name))
            throw new IOException("Perfil inválido.");
        if (!await Gate.WaitAsync(0, t))
            throw new IOException("Ya hay un cambio de perfil.");
        try
        {
            if (GamingTuning.Pending() is not null)
                throw new IOException("Restaura primero los ajustes Gaming pendientes.");
            var old = Load();
            if (string.IsNullOrWhiteSpace(plan))
            {
                Save(old with
                {
                    Name = name
                });
                return;
            }
            if (!Guid.TryParseExact(plan.Trim(), "D", out var guid))
                throw new IOException("GUID inválido.");
            var current = await Active(t);
            var id = guid.ToString();
            if (current == id)
            {
                Save(old with
                {
                    Name = name
                });
                return;
            }
            await ValidatePlan(id, t);
            // Preserve a recovery record if powercfg changes the plan but verification fails.
            if (old.BeforePlan is not null && old.AppliedPlan != current)
                throw new IOException("El plan cambió externamente; revisa la restauración pendiente antes de cambiarlo.");
            var pending = new UsageProfile(old.Name, old.BeforePlan ?? current, id);
            Save(pending);
            try
            {
                await SetExisting(id, t);
                Save(pending with
                {
                    Name = name
                });
            }
            catch
            {
                try
                {
                    if (await Active(CancellationToken.None) == current)
                        Save(old);
                }
                catch { }
                throw;
            }
        }
        finally { Gate.Release(); }
    }
    internal static async Task Restore(CancellationToken t)
    {
        if (!await Gate.WaitAsync(0, t))
            throw new IOException("Ya hay un cambio de perfil.");
        try
        {
            if (GamingTuning.Pending() is not null)
                throw new IOException("Restaura primero los ajustes Gaming pendientes.");
            var p = Load();
            if (p.BeforePlan is null || p.AppliedPlan is null)
                throw new IOException("No hay cambio de energía registrado.");
            if (await Active(t) != p.AppliedPlan)
                throw new IOException("El plan cambió desde ConfigMiPC; no se sobrescribe.");
            await SetExisting(p.BeforePlan, t);
            Save(new UsageProfile(p.Name));
        }
        finally { Gate.Release(); }
    }
}
