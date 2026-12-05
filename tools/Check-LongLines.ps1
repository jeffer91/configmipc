[CmdletBinding()]
param(
    [ValidateRange(80,400)][int]$MaxLength = 160,
    [string]$OutputPath = (Join-Path $env:RUNNER_TEMP 'ConfigMiPC-long-lines.json'),
    [switch]$FailOnLongLines
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location -LiteralPath $root
$files = @(git ls-files -- '*.cs')
if ($LASTEXITCODE -ne 0 -or $files.Count -eq 0) { throw 'No se pudo inventariar el código C# versionado.' }
$issues = [System.Collections.Generic.List[object]]::new()
$maxSeen = 0
foreach ($path in $files) {
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadLines((Join-Path $root $path), [Text.Encoding]::UTF8)) {
        $lineNumber++
        $length = $line.Length
        if ($length -gt $maxSeen) { $maxSeen = $length }
        if ($length -gt $MaxLength) {
            $issues.Add([ordered]@{
                path = $path
                line = $lineNumber
                length = $length
                preview = $line.Substring(0, [Math]::Min(120, $line.Length))
            })
        }
    }
}
$report = [ordered]@{
    threshold = $MaxLength
    filesScanned = $files.Count
    longLineCount = $issues.Count
    maximumLength = $maxSeen
    lines = @($issues)
}
$parent = Split-Path -Parent $OutputPath
if (!(Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputPath -Encoding utf8
Write-Host ('LONG_LINE_SUMMARY ' + ([ordered]@{threshold=$MaxLength;filesScanned=$files.Count;longLineCount=$issues.Count;maximumLength=$maxSeen;report=$OutputPath} | ConvertTo-Json -Compress))
foreach ($issue in $issues) {
    Write-Host ('LONG_LINE ' + ($issue | ConvertTo-Json -Compress))
}
if ($FailOnLongLines -and $issues.Count -gt 0) { throw "$($issues.Count) líneas superan $MaxLength caracteres." }
