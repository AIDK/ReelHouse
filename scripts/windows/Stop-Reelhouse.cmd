@echo off
rem Double-click to stop Reelhouse (see Stop-Reelhouse.ps1).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Stop-Reelhouse.ps1" %*
echo.
pause
