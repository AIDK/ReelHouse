@echo off
rem Double-click to stop Reelhouse starting at sign-in (see Uninstall-ReelhouseStartup.ps1).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall-ReelhouseStartup.ps1" %*
echo.
pause
