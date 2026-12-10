[CmdletBinding()]
param([switch]$VerifyGit, [switch]$VerifyProcessExit)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$runtime = Join-Path $root '.configmipc-runtime'
$lock = $null
$stage = $null

function Read-GitCommit([string]$Folder) {
    $git = Get-Command git.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $git) { throw 'Git para Windows no esta disponible en PATH.' }
    $gitPath = $git.Source
    $lines = @(& $gitPath -C $Folder rev-parse --verify HEAD)
    $code = $LASTEXITCODE
    $value = ($lines -join [Environment]::NewLine).Trim()
    if ($code -ne 0) {
        throw "Git no pudo identificar HEAD (codigo $code) en $Folder. Ejecuta git status."
    }
    if ($value -cnotmatch '\A[0-9a-f]{40}\z') {
        throw "Git devolvio una identidad inesperada de HEAD (longitud $($value.Length)). Ejecuta git rev-parse HEAD."
    }
    return $value
}

function Invoke-BuildProcess([string]$File, [string[]]$Arguments) {
    # Keep the process handle open before waiting: Windows PowerShell 5.1
    # can otherwise return a null ExitCode for Start-Process -PassThru.
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $File
    $info.Arguments = ($Arguments -join ' ')
    $info.UseShellExecute = $false
    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $info
    try {
        if (-not $process.Start()) { throw 'No se pudo iniciar el proceso de compilacion.' }
        $null = $process.Handle
        while (-not $process.WaitForExit(15000)) {
            Write-Host "Compilacion en curso (PID $($process.Id)); .NET aun no ha terminado."
        }
        $process.WaitForExit()
        $code = $process.ExitCode
        if ($null -eq $code) { throw 'No se pudo confirmar el codigo de salida del proceso.' }
        return [int]$code
    } finally { $process.Dispose() }
}

function Assert-LocalFolder([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Carpeta no segura o enlazada: $Path"
    }
}

function Read-ExpectedHash([string]$Path) {
    $text = (Get-Content -LiteralPath $Path -Raw).Trim()
    if ($text -notmatch '\A([A-Fa-f0-9]{64})[ \t]+ConfigMiPC-win-x64\.zip\z') {
        throw 'El archivo de integridad de la publicación tiene un formato incorrecto.'
    }
    return $Matches[1].ToUpperInvariant()
}

function Test-Installed([string]$Folder,[string]$Commit) {
    try {
        Assert-LocalFolder $Folder
        $info = Get-Content -LiteralPath (Join-Path $Folder 'install.json') -Raw | ConvertFrom-Json
        $exe = Join-Path $Folder 'ConfigMiPC.exe'
        if ($info.commit -ne $Commit -or $info.exeSha256 -notmatch '\A[0-9a-fA-F]{64}\z') { return $false }
        if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { return $false }
        return ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -eq $info.exeSha256)
    } catch { return $false }
}

try {
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'ConfigMiPC requiere Windows de 64 bits.' }
    if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'ARM64') {
        throw 'Esta distribución está preparada para Windows x64, no ARM64.'
    }
    if ($VerifyProcessExit) {
        $ok = Invoke-BuildProcess $env:ComSpec @('/d', '/c', 'exit 0')
        $failure = Invoke-BuildProcess $env:ComSpec @('/d', '/c', 'exit 7')
        if ($ok -ne 0 -or $failure -ne 7) { throw "Prueba de codigo de salida fallida: $ok / $failure" }
        Write-Host 'PASS: codigos de salida 0 y 7 comprobados.'
        exit 0
    }
    $commit = Read-GitCommit $root
    if ($VerifyGit) {
        Write-Host "HEAD verificado: $commit"
        exit 0
    }

    Assert-LocalFolder $root
    if (-not (Test-Path -LiteralPath $runtime)) { New-Item -ItemType Directory -Path $runtime | Out-Null }
    Assert-LocalFolder $runtime
    $lockPath = Join-Path $runtime 'launcher.lock'
    $lock = [IO.File]::Open($lockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    $app = Join-Path $runtime 'app'
    $exe = Join-Path $app 'ConfigMiPC.exe'

    if (-not (Test-Installed $app $commit)) {
        if (Get-Process -Name ConfigMiPC -ErrorAction SilentlyContinue) {
            throw 'Cierra la ventana de ConfigMiPC y desactiva Guardian desde su bandeja antes de actualizar. No se cerrarán procesos por la fuerza.'
        }
        $tag = "build-$commit"
        $url = "https://github.com/jeffer91/configmipc/releases/download/$tag"
        $stage = Join-Path $runtime ("staging-" + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $stage | Out-Null
        $zip = Join-Path $stage 'ConfigMiPC-win-x64.zip'
        $hashFile = Join-Path $stage 'SHA256-package.txt'
        $newApp = Join-Path $stage 'app'
        $expected = $null
        $source = 'release'
        Write-Host "Buscando compilación de ConfigMiPC ($($commit.Substring(0,12)))..."
        $releaseMissing = $false
        try {
            Invoke-WebRequest -UseBasicParsing -Uri "$url/SHA256-package.txt" -OutFile $hashFile -TimeoutSec 60
        } catch {
            $response = $_.Exception.Response
            if ($response -and [int]$response.StatusCode -eq 404) {
                $releaseMissing = $true
                Write-Host 'Release no disponible; buscando candidato de Actions o compilación local.'
            } else { throw }
        }
        if (-not $releaseMissing) {
            $expected = Read-ExpectedHash $hashFile
            Invoke-WebRequest -UseBasicParsing -Uri "$url/ConfigMiPC-win-x64.zip" -OutFile $zip -TimeoutSec 600
            if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected) {
                throw 'SHA-256 del paquete no coincide. No se instalará ni ejecutará.'
            }
            Expand-Archive -LiteralPath $zip -DestinationPath $newApp
        } else {
            $artifactReady = $false
            $gh = Get-Command gh.exe -ErrorAction SilentlyContinue
            if ($gh) {
                $env:GH_PROMPT_DISABLED = '1'
                $run = $null
                try {
                    $json = & $gh.Source run list --repo jeffer91/configmipc --workflow build-windows.yml --commit $commit --branch main --status success --limit 10 --json databaseId,headSha,conclusion 2>$null
                    if ($LASTEXITCODE -eq 0 -and $json) {
                        $run = @((($json -join [Environment]::NewLine) | ConvertFrom-Json) | Where-Object {
                            $_.headSha -eq $commit -and $_.conclusion -eq 'success' -and $_.databaseId
                        }) | Select-Object -First 1
                    }
                } catch { Write-Host 'No se pudo consultar Actions con GitHub CLI.' }
                if ($run) {
                    Write-Host "Descargando artefacto del commit exacto (Actions $($run.databaseId))..."
                    & $gh.Source run download "$($run.databaseId)" --repo jeffer91/configmipc --name ConfigMiPC-win-x64 --dir $newApp
                    if ($LASTEXITCODE -ne 0) {
                        throw 'No se descargó completamente el artefacto. Revisa gh auth status y vuelve a ejecutar.'
                    }
                    $artifactReady = $true
                    $source = 'actions'
                }
            }
            if (-not $artifactReady) {
                $dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
                $sdk = @()
                if ($dotnet) {
                    $sdk = @(& $dotnet.Source --list-sdks | Where-Object { $_ -match '^10\.\d+\.\d+' })
                }
                if (-not $dotnet -or $sdk.Count -eq 0) {
                    throw 'No hay Release ni artefacto accesible mediante GitHub CLI. Instala una vez el SDK .NET 10 con: winget install --id Microsoft.DotNet.SDK.10 --exact ; abre otra terminal y ejecuta Iniciar.cmd. Alternativa: instala GitHub CLI y ejecuta gh auth login.'
                }
                $changes = @(& git -C $root status --porcelain --untracked-files=normal)
                if ($LASTEXITCODE -ne 0 -or $changes.Count -gt 0) {
                    throw 'La compilación local requiere un repositorio limpio para identificar el commit. Revisa git status; no se descartarán cambios.'
                }
                $project = Join-Path $root 'src/ConfigMiPC/ConfigMiPC.csproj'
                Write-Host 'Compilando localmente con .NET 10 (candidato de desarrollo, no una Release verificada por CI)...'
                # Wait for the dotnet process itself, not its build-server descendants.
                $arguments = @('publish', ('"{0}"' -f $project), '-c', 'Release', '-r', 'win-x64',
                    '--self-contained', 'true', '--disable-build-servers', '-p:PublishSingleFile=true',
                    '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=None', '-p:DebugSymbols=false',
                    "-p:SourceRevisionId=$commit", '-o', ('"{0}"' -f $newApp))
                $buildCode = Invoke-BuildProcess $dotnet.Source $arguments
                if ($buildCode -ne 0) { throw "Fallo la compilacion local (codigo $buildCode)." }
                Write-Host '[1/4] Compilacion finalizada. Comprobando identidad y estado del repositorio...'
                $builtCommit = Read-GitCommit $root
                if ($builtCommit -ne $commit) { throw 'El commit cambió durante la compilación.' }
                $changes = @(& git -C $root status --porcelain --untracked-files=normal)
                if ($LASTEXITCODE -ne 0 -or $changes.Count -gt 0) { throw 'El repositorio cambió durante la compilación.' }
                Write-Host '[2/4] Calculando integridad del ejecutable local...'
                Assert-LocalFolder $newApp
                $builtExe = Join-Path $newApp 'ConfigMiPC.exe'
                if (-not (Test-Path -LiteralPath $builtExe -PathType Leaf)) { throw 'No se generó ConfigMiPC.exe.' }
                ((Get-FileHash -LiteralPath $builtExe -Algorithm SHA256).Hash + '  ConfigMiPC.exe') |
                    Set-Content -LiteralPath (Join-Path $newApp 'SHA256.txt') -Encoding ASCII
                $source = 'local'
            }
        }
        Write-Host '[3/4] Verificando manifiesto e instalando candidato...'
        Assert-LocalFolder $newApp
        $newExe = Join-Path $newApp 'ConfigMiPC.exe'
        $manifest = Join-Path $newApp 'SHA256.txt'
        if (-not (Test-Path -LiteralPath $newExe -PathType Leaf)) { throw 'El paquete no contiene ConfigMiPC.exe.' }
        $exeText = (Get-Content -LiteralPath $manifest -Raw).Trim()
        if ($exeText -notmatch '\A([A-Fa-f0-9]{64})[ \t]+ConfigMiPC\.exe\z') { throw 'Manifiesto del ejecutable inválido.' }
        $exeHash = $Matches[1].ToUpperInvariant()
        if ((Get-FileHash -LiteralPath $newExe -Algorithm SHA256).Hash -ne $exeHash) { throw 'Integridad del ejecutable incorrecta.' }
        @{commit=$commit;exeSha256=$exeHash;packageSha256=$expected;source=$source} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $newApp 'install.json') -Encoding UTF8

        if (Get-Process -Name ConfigMiPC -ErrorAction SilentlyContinue) { throw 'ConfigMiPC o Guardian se inició durante la descarga. Ciérralo antes de actualizar.' }
        $previous = $null
        if (Test-Path -LiteralPath $app) {
            Assert-LocalFolder $app
            $previous = Join-Path $runtime ("previous-" + [Guid]::NewGuid().ToString('N'))
            Move-Item -LiteralPath $app -Destination $previous
        }
        try {
            Move-Item -LiteralPath $newApp -Destination $app
            if (-not (Test-Installed $app $commit)) { throw 'No se pudo verificar la instalación final.' }
        } catch {
            if (Test-Path -LiteralPath $app) {
                Move-Item -LiteralPath $app -Destination (Join-Path $runtime ("failed-" + [Guid]::NewGuid().ToString('N')))
            }
            if ($previous -and (Test-Path -LiteralPath $previous)) {
                Move-Item -LiteralPath $previous -Destination $app
            }
            throw
        }
        # Keep previous builds for manual rollback; never touch user data.
        Write-Host "Candidato instalado. Integridad del ejecutable comprobada; origen: $source."
    } else {
        Write-Host 'ConfigMiPC ya está actualizado para este commit.'
    }

    # Native libraries extracted by the single-file runtime stay on the repository drive.
    $bundle = Join-Path $runtime 'bundle-cache'
    if (-not (Test-Path -LiteralPath $bundle)) { New-Item -ItemType Directory -Path $bundle | Out-Null }
    Assert-LocalFolder $bundle
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $bundle
    Write-Host '[4/4] Abriendo ConfigMiPC...'
    $startedApp = Start-Process -FilePath $exe -WorkingDirectory $app -PassThru
    try {
        Write-Host "Proceso iniciado (PID $($startedApp.Id))."
    } finally { $startedApp.Dispose() }
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
} finally {
    if ($lock) { $lock.Dispose() }
    if ($stage -and (Test-Path -LiteralPath $stage)) {
        # Only our freshly created staging directory; no recursive removal of user files.
        foreach ($name in @('ConfigMiPC-win-x64.zip','SHA256-package.txt')) {
            $tmp = Join-Path $stage $name
            if (Test-Path -LiteralPath $tmp -PathType Leaf) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
        }
        if (-not (Get-ChildItem -LiteralPath $stage -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $stage -ErrorAction SilentlyContinue
        }
    }
}
