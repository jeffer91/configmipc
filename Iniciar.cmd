@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Iniciar.ps1"
if errorlevel 1 (
  echo No se pudo iniciar ConfigMiPC. Revisa el mensaje anterior.
  pause
  exit /b 1
)
