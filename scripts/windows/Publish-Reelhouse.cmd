@echo off
rem Double-click to publish a new copy of Reelhouse to C:\Reelhouse\app (see Publish-Reelhouse.ps1).
rem Stop Reelhouse first, or use Update-Reelhouse.cmd which stops and starts it for you.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Publish-Reelhouse.ps1" %*
echo.
pause
