using System.Reflection;
namespace ConfigMiPC.Core;

// `npm start` compiles with -p:ConfigMiPCDevelopment=true. That build lives in
// src/ConfigMiPC/bin and is rebuilt on every start, so it must never install
// itself as Guardian (the running process would lock the file and break the
// next build) nor be replaced by the portable updater. Published builds (CI,
// installer, Iniciar.ps1) leave the property at its default, false.
internal static class BuildChannel
{
    internal const string MetadataKey = "ConfigMiPC.Development";
    internal const string GuardianMessage =
        "Modo desarrollo (npm start): Guardian no se inicia desde esta compilación para no bloquear la siguiente. " +
        "Para probar Guardian usa el ConfigMiPC.exe publicado (npm run portable o Releases).";
    internal const string UpdateMessage =
        "Modo desarrollo (npm start): esta compilación se actualiza con «git pull» y «npm start», no con el actualizador interno.";
    private static readonly Lazy<bool> development = new(() => Marked(
        Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>() ?? []));
    internal static bool IsDevelopment => development.Value;
    internal static bool Marked(IEnumerable<AssemblyMetadataAttribute> metadata) =>
        metadata.Any(a => a.Key == MetadataKey && string.Equals(a.Value, "true", StringComparison.OrdinalIgnoreCase));
}
