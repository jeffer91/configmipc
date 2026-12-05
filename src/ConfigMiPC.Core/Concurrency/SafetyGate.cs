using System.IO;
namespace ConfigMiPC.Core;

internal static class SafetyGate
{
    // Session-only opt-in; background Guardian never enables it.
    private static volatile bool retirementEnabled;
    internal static bool RetirementEnabled
    {
        get => retirementEnabled; set => retirementEnabled = value;
    }
    internal static void RequireRetirement()
    {
        if (!RetirementEnabled)
            throw new IOException("Retiro bloqueado en esta sesión. Valida con archivos de prueba y habilítalo en Configuración general.");
    }
}
