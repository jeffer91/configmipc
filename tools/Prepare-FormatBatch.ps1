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

function Format-Group([string]$ProjectPath, [string[]]$IncludePaths) {
    if ($IncludePaths.Count -eq 0) { throw "No hay archivos en $Group" }
    & dotnet restore $ProjectPath
    if ($LASTEXITCODE -ne 0) { throw 'Restore fallido' }
    & dotnet format whitespace $ProjectPath --no-restore --include @IncludePaths --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'Formato fallido' }
    & dotnet format whitespace $ProjectPath --no-restore --include @IncludePaths --verify-no-changes --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw 'El formato no es estable' }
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
        $allowed = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/Core/*' })
        Format-Group $project @($allowed | ForEach-Object { Join-Path $root $_ })
    }
    'modules' {
        $allowed = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/Modules/*' })
        Format-Group $project @($allowed | ForEach-Object { Join-Path $root $_ })
    }
    'ui-tests' {
        $ui = @($trackedCs | Where-Object { $_ -like 'src/ConfigMiPC/*' -and $_ -notmatch '^src/ConfigMiPC/(Core|Modules)/' })
        $testFiles = @($trackedCs | Where-Object { $_ -like 'tests/ConfigMiPC.SmokeTests/*' })
        $allowed = @($ui + $testFiles)
        Format-Group $project @($ui | ForEach-Object { Join-Path $root $_ })
        Format-Group $tests @($testFiles | ForEach-Object { Join-Path $root $_ })
    }
}
$changed = @(git diff --name-only --)
if ($LASTEXITCODE -ne 0) { throw 'No se pudo leer el diff' }
foreach ($path in $changed) {
    if ($path -notin $allowed) { throw "Archivo fuera del lote: $path" }
}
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
