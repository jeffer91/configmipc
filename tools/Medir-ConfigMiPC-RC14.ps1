[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedSha256,
    [ValidateRange(60,1800)][int]$GuardianSeconds = 180,
    [string]$OutputPath = (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) ('ConfigMiPC-RC14-mediciones-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json'))
)
$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path -LiteralPath $Exe).ProviderPath
if ([IO.Path]::GetFileName($exePath) -ne 'ConfigMiPC.exe') { throw 'Selecciona ConfigMiPC.exe original.' }
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exePath).ProductVersion
if ($version -notmatch '^1\.0\.0-rc\.14(?:\+.*)?$') { throw "Version no reconocida como RC14: $version" }
$sha = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
if ($sha -ne $ExpectedSha256) { throw 'El ejecutable no coincide con el SHA-256 proporcionado. No se iniciara.' }
$baseCommit = 'b375d3a1b59b91fdd50741be642d3a8f021f2d71'
if ($version -match '\+([a-fA-F0-9]{40})$' -and $Matches[1] -ne $baseCommit) { throw 'El ejecutable pertenece a otro commit.' }
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $OutputPath) { throw 'El informe ya existe. Selecciona otro nombre.' }
if (-not (Test-Path -LiteralPath (Split-Path -Parent $OutputPath) -PathType Container)) { throw 'La carpeta del informe no existe.' }
$session = (Get-Process -Id $PID).SessionId
function AppProcesses { @(Get-Process -Name ConfigMiPC -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session) }
function EnsureStopped { if (@(AppProcesses).Count -ne 0) { throw 'Cierra la interfaz y Guardian desde sus controles antes de continuar.' } }
Write-Host 'Usa RC14, conectado a corriente. Desactiva Guardian desde sus ajustes y cierra ConfigMiPC.'
$null = Read-Host 'Pulsa Enter cuando este cerrado'
EnsureStopped
$times = @()
for ($i=1; $i -le 3; $i++) {
    EnsureStopped
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath $exePath -WorkingDirectory (Split-Path -Parent $exePath) -PassThru
    while ($true) {
        $app.Refresh()
        if ($app.HasExited) { throw 'La interfaz termino antes de mostrar la ventana.' }
        if ($app.MainWindowHandle -ne 0 -and $app.MainWindowTitle -like '*Centro de control*') { break }
        if ($clock.Elapsed.TotalSeconds -ge 75) { throw 'No se detecto la ventana en 75 segundos; revisa la aplicacion. No se cerrara por la fuerza.' }
        Start-Sleep -Milliseconds 50
    }
    $clock.Stop()
    $times += [Math]::Round($clock.Elapsed.TotalMilliseconds,1)
    Write-Host "Arranque $($i): $($times[-1]) ms."
    $null = Read-Host 'Cierra normalmente la ventana, sin ejecutar ninguna accion, y pulsa Enter'
    EnsureStopped
    $app.Dispose()
}
$sorted = @($times | Sort-Object)
Write-Host 'Abre RC14, habilita Guardian manualmente y cierra solo la ventana principal. Deja el equipo en reposo.'
$null = Read-Host 'Pulsa Enter cuando Guardian este activo y la ventana cerrada'
$all = @(AppProcesses)
if ($all.Count -ne 1) { throw 'Debe existir exactamente un proceso ConfigMiPC de esta sesion.' }
$g = $all[0]
$details = Get-CimInstance Win32_Process -Filter "ProcessId=$($g.Id)"
if ($details.CommandLine -notmatch '(?:^|\s)--guardian(?:\s|$)' -or $g.Path -ne $exePath) { throw 'No se confirmo Guardian del mismo ejecutable RC14.' }
$logical = [int](Get-CimInstance Win32_ComputerSystem).NumberOfLogicalProcessors
if ($logical -lt 1) { throw 'No se identificaron los procesadores logicos.' }
$started = $g.StartTime
$g.Refresh()
$initialCpu = $g.TotalProcessorTime.TotalSeconds
$clock = [Diagnostics.Stopwatch]::StartNew()
$memory = @()
while ($true) {
    $g.Refresh()
    if ($g.HasExited -or $g.StartTime -ne $started) { throw 'Guardian termino o cambio de identidad durante la medicion.' }
    $current = @(AppProcesses)
    if ($current.Count -ne 1 -or $current[0].Id -ne $g.Id) { throw 'Cambio el proceso ConfigMiPC; medicion no comparable.' }
    $memory += $g.WorkingSet64 / 1MB
    if ($clock.Elapsed.TotalSeconds -ge $GuardianSeconds) { break }
    Start-Sleep -Seconds 1
}
$cpu = $g.TotalProcessorTime.TotalSeconds - $initialCpu
$elapsed = $clock.Elapsed.TotalSeconds
$clock.Stop()
$g.Dispose()
$stats = $memory | Measure-Object -Average -Maximum
$os = Get-CimInstance Win32_OperatingSystem
$result = [ordered]@{
    date = (Get-Date).ToString('o'); version = $version; executableSha256 = $sha
    expectedBaseCommit = $baseCommit; expectedExecutableSha256 = $ExpectedSha256.ToUpperInvariant()
    windowsBuild = $os.BuildNumber; logicalProcessors = $logical
    conditions = 'Arranque normal con Guardian desactivado; tres repeticiones. Guardian en reposo, ventana cerrada; condiciones declaradas por el operador.'
    startupMs = $times; startupMedianMs = $sorted[1]
    guardianSeconds = [Math]::Round($elapsed,2); guardianSamples = $memory.Count
    guardianCpuAveragePercent = [Math]::Round(100 * $cpu / $elapsed / $logical,3)
    guardianWorkingSetAverageMiB = [Math]::Round($stats.Average,2)
    guardianWorkingSetSampledPeakMiB = [Math]::Round($stats.Maximum,2)
}
$json = $result | ConvertTo-Json -Depth 4
$stream = [IO.File]::Open($OutputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes($json + [Environment]::NewLine)
    $stream.Write($bytes, 0, $bytes.Length)
    $stream.Flush()
} finally { $stream.Dispose() }
$result | ConvertTo-Json -Depth 4
Write-Host "Informe guardado: $OutputPath. Restaura manualmente la preferencia original de Guardian."
