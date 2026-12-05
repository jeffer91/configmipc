using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class StartupService
{
    internal static Task<string> Read(CancellationToken token) => WindowsQuery.ReadPowerShell("""
try { Get-CimInstance Win32_StartupCommand | Select-Object Name,Location,User | Format-Table -AutoSize | Out-String -Width 180 }
catch { 'Inventario no disponible: '+$_.Exception.Message }
'Inventario parcial: no muestra todos los mecanismos de inicio ni el estado habilitado real.'
""", token);
}
