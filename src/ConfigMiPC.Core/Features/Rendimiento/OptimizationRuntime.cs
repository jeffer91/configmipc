using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

// Conexión del motor RC14 con la base local, el historial y el contexto real del equipo.
internal sealed class LocalOptimizationStore(LocalDatabase database, bool history) : IOptimizationStore
{
    public T? Read<T>(string key) => database.Read<T>(key);
    public void Write<T>(string key, T value) => database.Write(key, value);
    public void History(string subject, string detail)
    {
        if (history)
            try
            {
                LocalHistory.Add("Optimización", subject, detail);
            }
            catch { }
    }
}

internal static class OptimizationRuntime
{
    internal static readonly TimeSpan GuardianInterval = TimeSpan.FromMinutes(10);
    internal static OptimizationEngine Default { get; } = new(WindowsPowerPlatform.Instance, new LocalOptimizationStore(LocalDatabase.Default, true), CurrentContext);

    internal static OptimizationContext CurrentContext()
    {
        bool game = false;
        try
        {
            game = GamingSession.KnownGameOrRecordingRunning();
        }
        catch { }
        bool saving = false;
        try
        {
            saving = ProfileService.Load().Name == "Ahorro energético";
        }
        catch { }
        string? other = null;
        try
        {
            if (GamingTuning.Pending() is not null)
                other = "Hay ajustes Gaming pendientes de restaurar.";
            else if (GameBoostRuntime.Default.Raised)
                other = "El modo juego está activo; se revisará al cerrar el juego.";
        }
        catch { other = "No se pudo leer el estado de Gaming."; }
        try
        {
            if (other is null && ProfileService.Load().BeforePlan is not null)
                other = "Hay un cambio de plan de un perfil pendiente de restaurar.";
        }
        catch { }
        return new(WindowsPowerPlatform.Instance.OnAcPower(), game, saving, other);
    }
}
