@echo off
setlocal
cd /d "%~dp0"
if not exist "%~dp0ConfigMiPC.exe" (
 echo Falta ConfigMiPC.exe. Extrae todo el ZIP en una carpeta local.
 pause
 exit /b 1
)
set "DOTNET_BUNDLE_EXTRACT_BASE_DIR=%~dp0.bundle-cache"
start "" "%~dp0ConfigMiPC.exe"
