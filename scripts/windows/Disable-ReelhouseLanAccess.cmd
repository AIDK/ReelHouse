@echo off
rem Double-click to remove the Reelhouse Windows Firewall rule (see Disable-ReelhouseLanAccess.ps1).
rem Needs administrator rights: Windows asks for permission, then a new window shows the result.
net session >nul 2>&1
if %errorlevel%==0 goto :admin
powershell.exe -NoProfile -Command "Start-Process -Verb RunAs -FilePath powershell.exe -ArgumentList '-NoProfile -ExecutionPolicy Bypass -NoExit -File \"%~dp0Disable-ReelhouseLanAccess.ps1\"'"
goto :eof
:admin
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Disable-ReelhouseLanAccess.ps1" %*
echo.
pause
