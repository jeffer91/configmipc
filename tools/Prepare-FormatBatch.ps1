[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('core','modules','ui-tests')][string]$Group
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location -LiteralPath $root
$project = 'src/ConfigMiPC/ConfigMiPC.csproj'
$tests = 'tests/ConfigMiPC.SmokeTests/ConfigMiPC.SmokeTests.csproj'
$core = 'src/ConfigMiPC.Core/ConfigMiPC.Core.csproj'

function Format-Project([string]$ProjectPath) {
    # Check the formatter on a disposable deliberately unformatted source file.
    # No path filter: Windows absolute-path matching returned zero changes in CI 126.
    $probe = Join-Path (Split-Path -Parent $ProjectPath) ('FormatProbe_' + [guid]::NewGuid().ToString('N') + '.cs')
    $probeText = 'namespace ConfigMiPC.FormatProbe; internal static class Probe{internal static int Sum(int a,int b)=>a+b;}'
    try {
        [IO.File]::WriteAllText((Join-Path $root $probe), $probeText)
        & dotnet restore $ProjectPath
        if ($LASTEXITCODE -ne 0) { throw 'Restore fallido' }
        & dotnet format whitespace $ProjectPath --no-restore --verbosity normal
        if ($LASTEXITCODE -ne 0) { throw 'Formato fallido' }
        $after = [IO.File]::ReadAllText((Join-Path $root $probe))
        if ($after -eq $probeText -or $after -notmatch 'int a, int b') {
            throw 'El formateador no modifico correctamente el archivo de control'
        }
        Write-Host "FORMAT_PROBE_OK $ProjectPath"
        # Positive code-style probe: an unused using must be removed without
        # changing executable statements or identifiers.
        $styleProbeText = 'using System.Collections;' + [Environment]::NewLine + 'namespace ConfigMiPC.FormatProbe; internal static class Probe { internal static int Sum(int a, int b) => a + b; }'
        [IO.File]::WriteAllText((Join-Path $root $probe), $styleProbeText)
        & dotnet format style $ProjectPath --no-restore --diagnostics IDE0005 --severity warn --verbosity normal
        if ($LASTEXITCODE -ne 0) { throw 'Formato de estilo fallido' }
        $styleAfter = [IO.File]::ReadAllText((Join-Path $root $probe))
        if ($styleAfter -match 'using System.Collections;') { throw 'El formateador no retiro el using de control' }
        Write-Host "STYLE_PROBE_OK $ProjectPath"
        & dotnet format style $ProjectPath --no-restore --diagnostics IDE0005 --severity warn --verify-no-changes --verbosity minimal
        if ($LASTEXITCODE -ne 0) { throw 'El estilo no es estable' }
        # Roslyn may need another pass after moving braces or multiline blocks.
        # The last check must pass; never suppress nonconvergent formatting.
        $stable = $false
        for ($pass = 1; $pass -le 5; $pass++) {
            & dotnet format whitespace $ProjectPath --no-restore --verify-no-changes --verbosity minimal
            $verifyExit = $LASTEXITCODE
            if ($verifyExit -eq 0) {
                $stable = $true
                Write-Host "FORMAT_STABLE $ProjectPath : comprobacion $pass"
                break
            }
            if ($verifyExit -ne 2 -or $pass -eq 5) {
                throw "El formato no es estable o fallo el SDK: codigo $verifyExit, comprobacion $pass"
            }
            Write-Host "FORMAT_RETRY $ProjectPath : pasada adicional $pass"
            & dotnet format whitespace $ProjectPath --no-restore --verbosity normal
            if ($LASTEXITCODE -ne 0) { throw 'Formato adicional fallido' }
        }
        if (-not $stable) { throw 'El formato no es estable' }
    } finally {
        if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe -Force }
    }
}
# Work only in a disposable clean checkout. Never commit or push from this script.
$before = @(git status --porcelain --untracked-files=no)
if ($LASTEXITCODE -ne 0) { throw 'No se pudo consultar el estado de Git' }
if ($before.Count -ne 0) {
    $before | ForEach-Object { Write-Host "Checkout modificado: $_" }
    git ls-files --eol -- | Where-Object { $_ -match 'i/crlf|i/mixed' } | ForEach-Object { Write-Host "Finales de linea: $_" }
    throw 'Se requiere un checkout limpio'
}
$trackedCs = @(git ls-files -- '*.cs')
if ($LASTEXITCODE -ne 0) { throw 'No se pudo inventariar C#' }
$allowed = @()
switch ($Group) {
    'core' {
        $allowed = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/Core/*' -or $_ -like 'src/ConfigMiPC.Core/*' })
    }
    'modules' {
        $allowed = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/Modules/*' })
    }
    'ui-tests' {
        $ui = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/*' -and $_ -notmatch '^src/ConfigMiPC/(Core|Modules)/' })
        $testFiles = @($trackedCs | Where-Object { $_ -like 'tests/ConfigMiPC.SmokeTests/*' })
        $allowed = @($ui + $testFiles)
    }
}
if ($allowed.Count -eq 0 -and $Group -ne 'modules') { throw "No hay archivos en $Group" }
# Modules is intentionally empty after B1.2; keep its manifest until B1.1 closes.
Format-Project $project
if ($Group -eq 'core') { Format-Project $core }
if ($Group -eq 'ui-tests') { Format-Project $tests }
$allChanges = @(git diff --name-only --)
if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer el diff' }
# Only tracked C# files may have changed. The checkout was clean before formatting.
foreach ($path in $allChanges) {
    if ($path -notin $trackedCs) { throw "Cambio inesperado fuera de C#: $path" }
}
# Each disposable checkout exports one disjoint group. Restore only formatter
# edits outside that group, never user edits (the initial clean check is mandatory).
$outside = @($allChanges | Where-Object { $_ -notin $allowed })
if ($outside.Count -gt 0) {
    & git restore --source=HEAD --worktree -- @outside
    if ($LASTEXITCODE -ne 0) { throw 'No se pudieron aislar los archivos del lote' }
}
$changed = @(git diff --name-only --)
if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer el diff del lote' }
foreach ($path in $changed) {
    if ($path -notin $allowed) { throw "Archivo fuera del lote: $path" }
}
Write-Host "FORMATTED_FILES $Group : $($changed.Count) de $($allowed.Count)"
# Git diff --ignore-all-space does not cover changes inside string literals.
# Roslyn whitespace formatting is the only source transformation permitted here.
# Compile and run the original contract tests on the formatted working tree.
& dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'Compilacion del lote fallida' }
& dotnet run --project $tests -c Release
if ($LASTEXITCODE -ne 0) { throw 'Pruebas del lote fallidas' }

$out = Join-Path $env:RUNNER_TEMP ('format-' + $Group)
New-Item -ItemType Directory -Path $out -Force | Out-Null
# Full file contents, not a patch interpreted by an external process. The
# manifest preserves the original Git blob and the formatted file digest.
$manifest = @()
foreach ($path in $changed) {
    $original = (git rev-parse ("HEAD:" + $path)).Trim()
    if ($LASTEXITCODE -ne 0) { throw "Blob anterior no identificado: $path" }
    $target = Join-Path $out $path
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath $path -Destination $target
    $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    $manifest += [ordered]@{path=$path; originalBlob=$original; sha256=$hash}
    # JSON lines permit deterministic retrieval from the Actions log. Chunk
    # base64 to avoid long-line truncation and preserve all source bytes.
    $encoded = [Convert]::ToBase64String([IO.File]::ReadAllBytes($target))
    $count = [int][Math]::Ceiling($encoded.Length / 3000.0)
    for ($i=0; $i -lt $count; $i++) {
        $length = [Math]::Min(3000, $encoded.Length - 3000*$i)
        $row = [ordered]@{path=$path; originalBlob=$original; sha256=$hash; index=$i; count=$count; data=$encoded.Substring(3000*$i,$length)}
        Write-Host ('FORMAT_CHUNK ' + ($row | ConvertTo-Json -Compress))
    }
}
$head = (git rev-parse HEAD).Trim()
[ordered]@{group=$Group; commit=$head; reviewed=$allowed.Count; changed=$manifest} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host ('FORMAT_SUMMARY ' + ([ordered]@{group=$Group; commit=$head; reviewed=$allowed.Count; changed=$changed.Count} | ConvertTo-Json -Compress))
