@echo off
rem Double-click to make Reelhouse start when you sign in to Windows (see Install-ReelhouseStartup.ps1).
rem Uses C:\Reelhouse\app. To use another folder, run this from a terminal: Install-ReelhouseStartup.cmd D:\Apps\Reelhouse
set "FOLDER=%~1"
if "%FOLDER%"=="" set "FOLDER=C:\Reelhouse\app"
if "%FOLDER:~-1%"=="\" set "FOLDER=%FOLDER:~0,-1%"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-ReelhouseStartup.ps1" -PublishFolder "%FOLDER%"
echo.
pause
