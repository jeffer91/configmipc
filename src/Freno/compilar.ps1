# Compila y firma freno.sys con un certificado propio y gratuito que se descarta al terminar.
param([string]$Salida = 'freno.sys', [string[]]$Extra = @())
$ErrorActionPreference = 'Stop'
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
$kit = "${env:ProgramFiles(x86)}\Windows Kits\10"
$ver = Get-ChildItem "$kit\Include" | Where-Object { Test-Path "$($_.FullName)\km\ntddk.h" } | Sort-Object Name | Select-Object -Last 1 -ExpandProperty Name
$inc = "$kit\Include\$ver"
$cmd = Join-Path $env:TEMP 'freno.cmd'
$obj = Join-Path $env:TEMP 'freno.obj'
Set-Content $cmd @"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul
cl /nologo /utf-8 /W4 /WX /O2 /c /kernel /GS- /Zl /D_AMD64_ /DAMD64 /D_WIN64 $Extra /I"$inc\km" /I"$inc\km\crt" /I"$inc\shared" /Fo"$obj" "$PSScriptRoot\freno.c" || exit /b 1
link /nologo /DRIVER /SUBSYSTEM:NATIVE /ENTRY:DriverEntry /NODEFAULTLIB /RELEASE /OUT:"$Salida" "$obj" "$kit\Lib\$ver\km\x64\ntoskrnl.lib" || exit /b 1
"@
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw 'No se compiló freno.sys' }
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=ConfigMiPC' -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddYears(15)
$null = Set-AuthenticodeSignature $Salida $cert -HashAlgorithm SHA256
Remove-Item "Cert:\LocalMachine\My\$($cert.Thumbprint)" -DeleteKey
