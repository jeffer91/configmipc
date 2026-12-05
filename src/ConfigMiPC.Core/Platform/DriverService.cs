using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class DriverService
{
    internal static Task<string> Read(CancellationToken token) => WindowsQuery.ReadPowerShell("""
try { Get-CimInstance Win32_PnPSignedDriver | Select-Object DeviceName,DriverProviderName,DriverVersion,DriverDate,IsSigned | Sort-Object DeviceName | Format-Table -AutoSize | Out-String -Width 220 }
catch { 'Inventario no disponible: '+$_.Exception.Message }
try {
 'Dispositivos con código de problema:'
 Get-CimInstance Win32_PnPEntity | Where-Object {$_.ConfigManagerErrorCode -ne 0} | Select-Object Name,ConfigManagerErrorCode | Format-Table -AutoSize | Out-String -Width 180
} catch { 'Estado de dispositivos no disponible: '+$_.Exception.Message }
'La fecha o versión por sí sola no demuestra que un controlador esté obsoleto.'
""", token, 90);
}
