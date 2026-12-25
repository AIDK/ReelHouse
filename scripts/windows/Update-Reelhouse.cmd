@echo off
rem Double-click after an update: stops Reelhouse, publishes the new version and starts it again.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Publish-Reelhouse.ps1" -Restart %*
echo.
pause
