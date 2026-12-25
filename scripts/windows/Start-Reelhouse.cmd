@echo off
rem Double-click to start Reelhouse in the background (see Start-Reelhouse.ps1).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-Reelhouse.ps1" %*
echo.
pause
