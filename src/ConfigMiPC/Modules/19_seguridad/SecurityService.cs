using ConfigMiPC.Core;
namespace ConfigMiPC.Modules;

internal static class SecurityService
{
    internal static Task<string> Read(CancellationToken token) => WindowsQuery.ReadPowerShell("""
function Section($name,[scriptblock]$query) {
 Write-Output ""; Write-Output "=== $name ==="
 try { $r=@(& $query); if($r.Count -eq 0){'No disponible'}else{$r | Format-List | Out-String -Width 180} }
 catch { 'No disponible: '+$_.Exception.Message }
}
Section 'Microsoft Defender' { Get-MpComputerStatus | Select-Object AntivirusEnabled,RealTimeProtectionEnabled,BehaviorMonitorEnabled,AntivirusSignatureLastUpdated,IsTamperProtected,AMRunningMode }
Section 'Firewall por perfil' { Get-NetFirewallProfile -PolicyStore ActiveStore | Select-Object Name,Enabled,DefaultInboundAction,DefaultOutboundAction }
Section 'Servicios de actualización' { Get-CimInstance Win32_Service -Filter "Name='wuauserv' OR Name='UsoSvc' OR Name='BITS'" | Select-Object Name,State,StartMode }
Section 'Arranque seguro UEFI' { [pscustomobject]@{SecureBoot=(Confirm-SecureBootUEFI)} }
Section 'Cifrado' { Get-BitLockerVolume | Select-Object MountPoint,VolumeStatus,ProtectionStatus,EncryptionPercentage }
Section 'Activación Windows' { Get-CimInstance SoftwareLicensingProduct -Filter "ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL" | Select-Object Name,LicenseStatus }
'LicenseStatus=1 corresponde a una entrada con licencia. No se muestran claves ni protectores.'
'Un servicio de actualización detenido puede ser normal por inicio bajo demanda; no equivale a actualizaciones desactivadas.'
'Defender puede operar en modo pasivo si otro antivirus está instalado. Consulta Seguridad de Windows.'
""", token);
}
