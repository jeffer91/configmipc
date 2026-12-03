@echo off
setlocal
cd /d "%~dp0"
if not exist "%~dp0ConfigMiPC.exe" (
 echo Falta ConfigMiPC.exe. Revisa la carpeta de instalacion.
 pause
 exit /b 1
)
set "DOTNET_BUNDLE_EXTRACT_BASE_DIR=%~dp0.bundle-cache"
start "" /wait "%~dp0ConfigMiPC.exe"
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
 echo ConfigMiPC termino con codigo %RC%.
 echo Consulta el registro en %%LOCALAPPDATA%%\ConfigMiPC\startup-error.log si existe.
 pause
)
exit /b %RC%
