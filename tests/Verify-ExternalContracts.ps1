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

# Preserve the names of all direct and imported legacy documents.
foreach ($token in @('target.json','profile.json','folder-verification.json','guardian-settings.json','guardian-state.json','rules.json','storage-history.json','install.json')) {
    Require-Text $code $token 'archivo anterior'
}
foreach ($token in @('install.json','commit=$commit','exeSha256=$exeHash','packageSha256=$expected')) {
    Require-Text $launcher $token 'manifiesto Git'
}
# Test only the actual launcher validation functions, not its top-level download/install.
$tokens = $null
$errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'Iniciar.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'No se pudo analizar Iniciar.ps1' }
foreach ($name in @('Assert-LocalFolder','Test-Installed')) {
    $definition = $ast.Find({param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name}, $true)
    if ($null -eq $definition) { throw "Función del lanzador ausente: $name" }
    . ([scriptblock]::Create($definition.Extent.Text))
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ('ConfigMiPC-install-contract-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $manifest = $fixture.legacy.'install.json'
    $exe = Join-Path $temp 'ConfigMiPC.exe'
    [IO.File]::WriteAllText($exe, 'fixture no ejecutable')
    $manifest.exeSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    $manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $temp 'install.json') -Encoding UTF8
    if (-not (Test-Installed $temp $manifest.commit)) { throw 'Manifiesto RC14 no reconocido' }
    Write-Host 'PASS: lector real de install.json'
    if (Test-Installed $temp ('0' * 40)) { throw 'Se aceptó un commit incorrecto' }
    Write-Host 'PASS: install.json rechaza otro commit'
    [IO.File]::AppendAllText($exe, 'alterado')
    if (Test-Installed $temp $manifest.commit) { throw 'Se aceptó un binario alterado' }
    Write-Host 'PASS: install.json rechaza hash incorrecto'
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
