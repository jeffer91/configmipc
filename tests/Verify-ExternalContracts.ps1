# B1.0: external compatibility identifiers, independent of source paths.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
$code = (Get-ChildItem -LiteralPath $src -Recurse -File |
    Where-Object { $_.Extension -in '.cs','.xaml','.csproj' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
    ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }) -join "\n"
function Require-Text([string]$body, [string]$token, [string]$scope) {
    if (-not $body.Contains($token)) { throw "Contrato RC14 ausente ($scope): $token" }
    Write-Host "PASS: identificador $scope : $token"
}
# Both C# escaped strings and verbatim strings are valid spellings.
foreach ($name in @('ApplicationRunning','Setup','UI.','Guardian.','Migration','Rules')) {
    $value = 'Local\ConfigMiPC.' + $name
    if (-not ($code.Contains('"' + $value + '"') -or $code.Contains('"' + $value.Replace('\','\\') + '"'))) {
        throw "Mutex RC14 ausente: $value"
    }
    Write-Host "PASS: mutex $value"
}
foreach ($arg in @('--guardian','--apply-update','--updated','--verify-ui','--verify-uninstall')) {
    Require-Text $code ('"' + $arg + '"') 'argumento'
}
foreach ($name in @('ConfigMiPC.exe','ConfigMiPC.Guardian.','operation.lock','foreground.lock','configmipc.db','Centro de control','ConfigMiPC-win-x64.zip','SHA256.txt','build-')) {
    Require-Text $code $name 'aplicación'
}
$fixture = Get-Content -LiteralPath (Join-Path $root 'tests/fixtures/rc14-contracts.json') -Raw | ConvertFrom-Json
foreach ($key in $fixture.snapshots.PSObject.Properties.Name) {
    Require-Text $code ('"' + $key + '"') 'clave SQLite'
}
$installer = Get-Content -LiteralPath (Join-Path $root 'installer/ConfigMiPC.iss') -Raw
foreach ($token in @('AppId=ConfigMiPC.Jeff','AppMutex=Local\ConfigMiPC.ApplicationRunning','SetupMutex=Local\ConfigMiPC.Setup','ConfigMiPC.exe','--verify-uninstall','Abrir-ConfigMiPC.cmd')) {
    Require-Text $installer $token 'instalador'
}
$workflow = Get-Content -LiteralPath (Join-Path $root '.github/workflows/build-windows.yml') -Raw
foreach ($token in @('ConfigMiPC-win-x64.zip','ConfigMiPC-Setup.exe','ConfigMiPC.exe','SHA256-package.txt','SHA256-exe.txt','SHA256-setup.txt','SHA256.txt','build-$env:GITHUB_SHA','--verify-ui','Centro de control','PublishSingleFile=true','--self-contained true')) {
    Require-Text $workflow $token 'distribución'
}
$launcher = Get-Content -LiteralPath (Join-Path $root 'Iniciar.ps1') -Raw
foreach ($token in @('ConfigMiPC.exe','ConfigMiPC-win-x64.zip','SHA256-package.txt','SHA256.txt','build-$commit')) {
    Require-Text $launcher $token 'lanzador Git'
}
$portable = Get-Content -LiteralPath (Join-Path $root 'Abrir-ConfigMiPC.cmd') -Raw
Require-Text $portable 'ConfigMiPC.exe' 'lanzador portable'
Require-Text (Get-Content -LiteralPath (Join-Path $root 'Iniciar.cmd') -Raw) 'Iniciar.ps1' 'lanzador cmd'
