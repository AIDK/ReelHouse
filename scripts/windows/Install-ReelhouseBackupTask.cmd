@echo off
rem Double-click to schedule a nightly backup at 03:30 (see Install-ReelhouseBackupTask.ps1).
rem Uses C:\Reelhouse\app and keeps backups in the Reelhouse data folder. For a backup folder on another drive, run from a terminal:
rem   powershell -ExecutionPolicy Bypass -File Install-ReelhouseBackupTask.ps1 -PublishFolder C:\Reelhouse\app -BackupFolder D:\Backups\Reelhouse
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-ReelhouseBackupTask.ps1" -PublishFolder "C:\Reelhouse\app" %*
echo.
pause
