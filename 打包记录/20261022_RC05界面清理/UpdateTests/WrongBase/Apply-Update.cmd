@echo off
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-Update.ps1"
if errorlevel 1 (
  echo Update failed. See ProgramData ElectrodeDet Logs Installer.
  pause
  exit /b 1
)
echo Update completed.
pause
