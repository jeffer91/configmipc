# ConfigMiPC 0.1 - Windows 11 / PowerShell 5.1
# Run as the normal Windows user. No global execution policy changes.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$root = 'D:\ConfigMiPC'
$catalog = @(
    @{Name='Brave'; Id='Brave.Brave'; Url='https://brave.com/download/'}
    @{Name='Foxit PDF Reader'; Id='Foxit.FoxitReader'; Url='https://www.foxit.com/pdf-reader/'}
    @{Name='Visual Studio Code'; Id='Microsoft.VisualStudioCode'; Url='https://code.visualstudio.com/download'}
    @{Name='Git'; Id='Git.Git'; Url='https://git-scm.com/downloads'}
    @{Name='Node.js LTS'; Id='OpenJS.NodeJS.LTS'; Url='https://nodejs.org/'}
    @{Name='FFmpeg'; Id='Gyan.FFmpeg'; Url='https://ffmpeg.org/download.html'}
    @{Name='OBS Studio'; Id='OBSProject.OBSStudio'; Url='https://obsproject.com/download'}
    @{Name='GitHub Desktop'; Id='GitHub.GitHubDesktop'; Url='https://desktop.github.com/'}
    @{Name='Python 3.13'; Id='Python.Python.3.13'; Url='https://www.python.org/downloads/'}
    @{Name='7-Zip'; Id='7zip.7zip'; Url='https://www.7-zip.org/'}
    @{Name='Telegram'; Id='Telegram.TelegramDesktop'; Url='https://desktop.telegram.org/'}
    @{Name='WhatsApp (web, opcion gratuita)'; Url='https://web.whatsapp.com/'}
    @{Name='Word (web gratuito)'; Url='https://word.cloud.microsoft/'}
    @{Name='Excel (web gratuito)'; Url='https://excel.cloud.microsoft/'}
    @{Name='Claude (web)'; Url='https://claude.ai/'}
    @{Name='ChatGPT (web)'; Url='https://chatgpt.com/'}
    @{Name='PokeMMO (instalacion guiada)'; Url='https://pokemmo.com/en/downloads/'; Manual=$true}
    @{Name='FC 26 (instalacion guiada)'; Url='https://www.ea.com/games/ea-sports-fc/fc-26'; Manual=$true}
)
$folders = [ordered]@{
    Desktop='Escritorio'; Personal='Documentos'; Downloads='Descargas'; Pictures='Imagenes'; Music='Musica'; Videos='Videos'
}
$known = @{
    Desktop='B4BFCC3A-DB2C-424C-B029-7FE99A87C641'
    Personal='FDD39AD0-238F-46AF-ADB4-6C85480369C7'
    Downloads='374DE290-123F-4565-9164-39C4925E467B'
    Pictures='33E28130-4E1E-4676-835A-98395C3BC3BB'
    Music='4BD8D571-6D19-48D3-BE97-422220080E43'
    Videos='18989B1D-99B5-455B-841C-AB7C74E4DDFC'
}
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class KnownFolderApi {
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
    static extern int SHSetKnownFolderPath(ref Guid id, uint flags, IntPtr token, string path);
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    public static void Set(string id, string path) {
        Guid guid = new Guid(id);
        Marshal.ThrowExceptionForHR(SHSetKnownFolderPath(ref guid, 0, IntPtr.Zero, path));
    }
    public static string Get(string id) {
        Guid guid = new Guid(id); IntPtr p;
        Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(ref guid, 0, IntPtr.Zero, out p));
        try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
    }
}
'@
function Write-Log([string]$msg) {
    $line = ('{0:HH:mm:ss}  {1}' -f (Get-Date), $msg)
    $log.AppendText($line + [Environment]::NewLine)
    if (Test-Path -LiteralPath (Join-Path $root 'Registros')) {
        try { Add-Content -LiteralPath (Join-Path $root 'Registros\actividad.log') -Value $line -Encoding UTF8 } catch {}
    }
    $form.Refresh()
}
function Confirm([string]$msg) {
    return [Windows.Forms.MessageBox]::Show($msg,'ConfigMiPC','YesNo','Question') -eq 'Yes'
}
function Initialize-Root {
    $drive = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='D:'"
    if (!$drive -or $drive.DriveType -ne 3 -or $env:SystemDrive -eq 'D:') { throw 'D: debe ser un disco local distinto de Windows.' }
    if ($drive.FreeSpace -lt 10GB) { throw 'D: tiene menos de 10 GB disponibles.' }
    foreach ($p in @('Programas','Juegos','Proyectos','Multimedia','Cache','Respaldos','Registros','Accesos','Escritorio','Documentos','Descargas','Imagenes','Musica','Videos','Mantenimiento')) {
        New-Item -ItemType Directory -Path (Join-Path $root $p) -Force | Out-Null
    }
    Write-Log "Carpetas listas: $root"
}
function Get-Diagnosis {
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $ram = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB
    $gpu = (Get-CimInstance Win32_VideoController | ForEach-Object Name) -join ', '
    $lines = @("CPU: $($cpu.Name)", ('RAM: {0:N1} GB' -f $ram), "GPU: $gpu")
    foreach ($d in (Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3')) {
        $lines += ('{0}  {1:N1} GB libres / {2:N1} GB' -f $d.DeviceID, ($d.FreeSpace/1GB), ($d.Size/1GB))
    }
    $summary.Text = $lines -join [Environment]::NewLine
    Write-Log 'Diagnostico actualizado.'
    try {
        foreach ($disk in (Get-PhysicalDisk -ErrorAction Stop)) {
            Write-Log "$($disk.FriendlyName): $($disk.HealthStatus) / $($disk.OperationalStatus)"
        }
    } catch { Write-Log 'Salud de discos no disponible para esta cuenta/controlador.' }
}
function Move-EmptyFolders {
    Initialize-Root
    $manifest = Join-Path $root 'Respaldos\carpetas.json'
    $history = @()
    if (Test-Path -LiteralPath $manifest) { $history = @(Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json) }
    foreach ($key in $folders.Keys) {
        try {
            $old = [KnownFolderApi]::Get($known[$key])
            $new = Join-Path $root $folders[$key]
            if ($old -eq $new) { Write-Log "$key ya configurado."; continue }
            $profile = [IO.Path]::GetFullPath($env:USERPROFILE).TrimEnd('\') + '\'
            if (!$old.StartsWith($profile,[StringComparison]::OrdinalIgnoreCase) -or $old -match 'OneDrive|Dropbox|Google Drive') {
                Write-Log "Omitido $key : ubicacion externa o sincronizada."; continue
            }
            if (!(Test-Path -LiteralPath $old -PathType Container)) { Write-Log "Omitido $key : origen no disponible."; continue }
            if ((Get-Item -LiteralPath $old -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { Write-Log "Omitido $key : enlace."; continue }
            if (@(Get-ChildItem -LiteralPath $old -Force | Where-Object Name -ne 'desktop.ini').Count -gt 0) {
                Write-Log "Omitido $key : contiene archivos. Mover manualmente desde Propiedades > Ubicacion."; continue
            }
            if (@(Get-ChildItem -LiteralPath $new -Force | Where-Object Name -ne 'desktop.ini').Count -gt 0) { Write-Log "Omitido $key : destino no vacio."; continue }
            $entry = [pscustomobject]@{Id=$known[$key]; Name=$key; Original=$old; Target=$new}
            $history += $entry
            ConvertTo-Json -InputObject @($history) -Depth 4 | Set-Content -LiteralPath $manifest -Encoding UTF8
            [KnownFolderApi]::Set($known[$key],$new)
            if ([KnownFolderApi]::Get($known[$key]) -ne $new) { throw 'No se pudo verificar la nueva ubicacion.' }
            Write-Log "$key : $new"
        } catch { Write-Log "Error $key : $_" }
    }
    Write-Log 'Cerrar sesion y volver a entrar para actualizar Explorer.'
}
function Restore-Folders {
    $manifest = Join-Path $root 'Respaldos\carpetas.json'
    if (!(Test-Path -LiteralPath $manifest)) { throw 'No existe un registro de carpetas.' }
    $entries = @(Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json)
    for ($i=$entries.Count-1; $i -ge 0; $i--) {
        $e=$entries[$i]
        try {
            if ($known[$e.Name] -ne $e.Id) { continue }
            if ([KnownFolderApi]::Get($e.Id) -ne $e.Target) { continue }
            if (!(Test-Path -LiteralPath $e.Original -PathType Container)) { throw 'Origen no disponible; restauracion manual.' }
            if (@(Get-ChildItem -LiteralPath $e.Target -Force | Where-Object Name -ne 'desktop.ini').Count -gt 0) {
                Write-Log "Omitido $($e.Name): D contiene archivos; moverlos manualmente."; continue
            }
            [KnownFolderApi]::Set($e.Id,$e.Original)
            Write-Log "Restaurado $($e.Name)"
        } catch { Write-Log "Error al restaurar: $_" }
    }
}
function Install-Selected {
    Initialize-Root
    $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
    foreach ($i in @($apps.CheckedIndices)) {
        $a = $catalog[[int]$i]
        try {
            if (!$a.Id) {
                $safe = ($a.Name -replace '[^a-zA-Z0-9 .()-]','_')
                $shortcut = Join-Path $root "Accesos\$safe.url"
                @('[InternetShortcut]',"URL=$($a.Url)") | Set-Content -LiteralPath $shortcut -Encoding ASCII
                if ($a.Manual) { Write-Log "$($a.Name): guia guardada. Instalar manualmente en D:\ConfigMiPC\Juegos." }
                else { Write-Log "$($a.Name): acceso web creado en D." }
                continue
            }
            if (!$winget) { Write-Log "$($a.Name): WinGet no disponible. Abre App Installer en Microsoft Store."; continue }
            $target = Join-Path $root ('Programas\' + $a.Id)
            $args = @('install','--id',$a.Id,'--exact','--source','winget','--location',('"' + $target + '"'),'--interactive','--accept-source-agreements')
            Write-Log "Solicitando $($a.Name) en $target. Revisa destino y licencia en el instalador."
            $proc = Start-Process -FilePath $winget.Source -ArgumentList $args -Wait -PassThru
            if ($proc.ExitCode -eq 0) { Write-Log "$($a.Name): WinGet finalizo correctamente. Ubicacion real pendiente de verificar." }
            else { Write-Log "$($a.Name): codigo $($proc.ExitCode). Consultar instalador; no se reintenta en C." }
        } catch { Write-Log "Error $($a.Name): $_" }
    }
}
function Enable-Monitor {
    Initialize-Root
    $monitor = Join-Path $root 'Mantenimiento\Monitor.ps1'
    @'
$drive = Get-CimInstance Win32_LogicalDisk -Filter ("DeviceID='" + $env:SystemDrive + "'")
if ($drive -and $drive.FreeSpace -lt 30GB) {
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show(
        ('Disco del sistema: {0:N1} GB libres. Revisa Almacenamiento de Windows.' -f ($drive.FreeSpace/1GB)),
        'ConfigMiPC - Alerta de almacenamiento')
}
'@ | Set-Content -LiteralPath $monitor -Encoding ASCII
    $action = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument ('-NoProfile -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File "' + $monitor + '"')
    $trigger = New-ScheduledTaskTrigger -Daily -At 9am
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName 'ConfigMiPC-Disco' -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
    Write-Log 'Monitor diario de 30 GB registrado; avisa durante la sesion de usuario.'
}
function Export-Inventory {
    Initialize-Root
    $data = @{
        Date=(Get-Date).ToString('o')
        CPU=@(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors)
        GPU=@(Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion)
        Disks=@(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | Select-Object DeviceID,Size,FreeSpace)
        Apps=@(Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName | Select-Object DisplayName,DisplayVersion)
    }
    $path = Join-Path $root ('Respaldos\inventario-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json')
    $data | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $path -Encoding UTF8
    Write-Log "Inventario local guardado: $path. No es respaldo de archivos."
}
$form = New-Object Windows.Forms.Form
$form.Text='ConfigMiPC 0.1 | Windows 11'
$form.Size=New-Object Drawing.Size(1000,760)
$form.MinimumSize=New-Object Drawing.Size(1000,760)
$form.StartPosition='CenterScreen'
$form.BackColor=[Drawing.Color]::White
$form.Font=New-Object Drawing.Font('Segoe UI',10)
$title=New-Object Windows.Forms.Label
$title.Text='ConfigMiPC | Protege tu disco C'
$title.Font=New-Object Drawing.Font('Segoe UI',20,[Drawing.FontStyle]::Bold)
$title.SetBounds(20,12,940,42); $form.Controls.Add($title)
$summary=New-Object Windows.Forms.Label
$summary.SetBounds(20,62,940,115); $form.Controls.Add($summary)
$apps=New-Object Windows.Forms.CheckedListBox
$apps.CheckOnClick=$true
$apps.SetBounds(20,185,350,390)
foreach ($a in $catalog) { [void]$apps.Items.Add($a.Name,$true) }
$form.Controls.Add($apps)
$log=New-Object Windows.Forms.TextBox
$log.Multiline=$true; $log.ReadOnly=$true; $log.ScrollBars='Vertical'
$log.SetBounds(385,185,575,390); $form.Controls.Add($log)
function Add-Button($label,$x,$y,$w,[scriptblock]$action) {
    $b=New-Object Windows.Forms.Button
    $b.Text=$label; $b.SetBounds($x,$y,$w,32)
    $b.Tag=$action
    $b.Add_Click({
        param($sender,$eventArgs)
        try { $form.Cursor=[Windows.Forms.Cursors]::WaitCursor; & $sender.Tag }
        catch { Write-Log "Error: $_" }
        finally { $form.Cursor=[Windows.Forms.Cursors]::Default }
    })
    $form.Controls.Add($b)
}
Add-Button 'Diagnostico' 20 590 145 { Get-Diagnosis }
Add-Button 'Crear carpetas D' 175 590 145 { if (Confirm 'Crear estructura en D sin borrar archivos?') { Initialize-Root } }
Add-Button 'Redirigir carpetas' 330 590 145 { if (Confirm 'Redirigir solo carpetas personales vacias a D?') { Move-EmptyFolders } }
Add-Button 'Instalar seleccion' 485 590 145 { if (Confirm 'Ejecutar instaladores seleccionados? Algunos pueden usar C.') { Install-Selected } }
Add-Button 'Monitor 30 GB' 640 590 145 { if (Confirm 'Registrar alerta diaria de espacio libre?') { Enable-Monitor } }
Add-Button 'Inventario' 795 590 165 { Export-Inventory }
Add-Button 'Almacenamiento' 20 632 145 { Start-Process 'ms-settings:storagesense' }
Add-Button 'Inicio de apps' 175 632 145 { Start-Process 'ms-settings:startupapps' }
Add-Button 'Graficos' 330 632 145 { Start-Process 'ms-settings:display-advancedgraphics' }
Add-Button 'Restaurar carpetas' 485 632 145 { if (Confirm 'Restaurar solo carpetas vacias y previamente registradas?') { Restore-Folders } }
Add-Button 'Abrir D' 640 632 145 { Initialize-Root; Invoke-Item -LiteralPath $root }
Add-Button 'Configurar todo' 795 632 165 {
    if (Confirm 'Crear carpetas, redirigir las vacias, instalar seleccion y activar monitor? No se borraran archivos.') {
        Initialize-Root; Move-EmptyFolders; Install-Selected
        try { Enable-Monitor } catch { Write-Log "Monitor no registrado: $_" }
        Get-Diagnosis
    }
}
$form.Add_Shown({ try { Get-Diagnosis } catch { Write-Log "Diagnostico: $_" } })
[void]$form.ShowDialog()
