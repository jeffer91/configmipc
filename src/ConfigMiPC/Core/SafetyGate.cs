using System.IO;
namespace ConfigMiPC.Core;
internal static class SafetyGate
{
    // Session-only opt-in; background Guardian never enables it.
    internal static bool RetirementEnabled { get; set; }
    internal static void RequireRetirement()
    {
        if(!RetirementEnabled)throw new IOException("Retiro bloqueado en esta sesión. Valida con archivos de prueba y habilítalo en Configuración general.");
    }
}
