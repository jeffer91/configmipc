using System.IO;
namespace ConfigMiPC.Core;

internal static class SafetyGate
{
    // Session-only opt-in; background Guardian never enables it.
    private static volatile bool retirementEnabled;
    // Permiso de una sola acción: la interfaz lo abre solo después de que el usuario confirma ese retiro.
    // Vale únicamente dentro de esa llamada; no habilita a Guardian ni a otras operaciones.
    private static readonly AsyncLocal<int> confirmed = new();
    internal static bool RetirementEnabled
    {
        get => retirementEnabled; set => retirementEnabled = value;
    }
    internal static T Confirmed<T>(Func<T> action)
    {
        confirmed.Value++;
        try
        {
            return action();
        }
        finally { confirmed.Value--; }
    }
    internal static void RequireRetirement()
    {
        if (!RetirementEnabled && confirmed.Value == 0)
            throw new IOException("Retiro bloqueado en esta sesión. Habilítalo en Ajustes > Preferencias.");
    }
}
