# Home setup: start at sign-in, backups, logs

For running Reelhouse on your own Windows 11 PC at home. Nothing here opens Reelhouse to the internet. Do not forward ports or use tunnels (see `docs/decisions/0003-local-accounts-lan-http.md`).

## 1. Publish a copy to run from
From the repository root:

    dotnet publish src\Reelhouse.Web -c Release -o C:\Reelhouse\app

Run it any time to update the installed copy (stop Reelhouse first). Your data lives in `%LOCALAPPDATA%\Reelhouse`, not in that folder, so updating never touches it.

## 2. Start Reelhouse when you sign in
In PowerShell, from the repository root (no administrator rights needed):

    .\scripts\windows\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app -WhatIf   # shows what it would do
    .\scripts\windows\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app

This creates a scheduled task for your own account. It runs hidden, waits 20 seconds after sign-in, and restarts Reelhouse up to three times if it stops. Start it right away with `Start-ScheduledTask -TaskName Reelhouse`. Remove it with `.\scripts\windows\Uninstall-ReelhouseStartup.ps1`. If a script is blocked, run it with `powershell -ExecutionPolicy Bypass -File <script> ...`.

The task keeps the default address (`127.0.0.1`, this PC only). To let other devices on your home network in, follow "Local network access" in the README, and allow the port in Windows Firewall for the **Private** network profile only.

## 3. Backups
A backup is a zip with the database (accounts, libraries, matches, watch progress, settings) and the stored pictures. It never contains your media files. It can be made while Reelhouse is running.

    dotnet C:\Reelhouse\app\Reelhouse.Web.dll backup D:\Backups\Reelhouse --keep 10

Without a folder it writes to `%LOCALAPPDATA%\Reelhouse\backups`. The newest `--keep` files (default 10) are kept. For a nightly backup:

    .\scripts\windows\Install-ReelhouseBackupTask.ps1 -PublishFolder C:\Reelhouse\app -BackupFolder D:\Backups\Reelhouse

Put the folder on another drive, or sync it somewhere you trust, otherwise a failed drive takes the backups with it.

### Restoring
1. Stop Reelhouse (Task Manager, or `Stop-ScheduledTask -TaskName Reelhouse`).
2. Run: `dotnet C:\Reelhouse\app\Reelhouse.Web.dll restore D:\Backups\Reelhouse\reelhouse-backup-<date>.zip` and type `RESTORE` when asked.
3. Start Reelhouse again.

The restore checks the zip first (only the expected files, an intact database) and changes nothing if anything is wrong. The database and pictures it replaces are kept in the data folder as `reelhouse.db.before-restore-<time>` and `artwork.before-restore-<time>`; delete them when you are happy. The TMDB key is stored encrypted for your Windows account, so after restoring on a different account, enter it again in Settings. A backup from a newer Reelhouse than the one you run is not supported; update first.

## 4. Logs
Logs are written to `%LOCALAPPDATA%\Reelhouse\logs\reelhouse-<date>.log`, one file per day, started again at 10 MB, and files older than 14 days are deleted automatically. They hold what the server reports (start-up, errors, warnings); they do not contain passwords or your TMDB key. If a problem happens, the newest log file is the first thing to look at.

## 5. Check list after setting up
- Sign out of Windows and in again: Reelhouse answers at http://127.0.0.1:7420/health with `Healthy`.
- A backup zip appears in your backup folder after the first scheduled run (or run the backup command once by hand).
- `Reelhouse.Web.dll restore` of that zip into a spare data folder works (set `Reelhouse__DataFolder` to a test folder first).
