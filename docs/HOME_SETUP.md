# Home setup: start at sign-in, backups, logs

For running Reelhouse on your own Windows 11 PC at home. Nothing here opens Reelhouse to the internet. Do not forward ports or use tunnels (see `docs/decisions/0003-local-accounts-lan-http.md`).

## 1. Publish a copy to run from
From the repository root, in PowerShell:

    .\scripts\windows\Publish-Reelhouse.ps1 -WhatIf     # shows what it would do
    .\scripts\windows\Publish-Reelhouse.ps1

This builds Reelhouse in Release mode into `C:\Reelhouse\app` (use `-PublishFolder D:\Apps\Reelhouse` for another folder). Run it again any time to update. If Reelhouse is running from that folder, add `-Restart` to stop it, publish and start it again (through the sign-in task if you made one), or `-StopRunning` to only stop it. The script refuses folders inside the repository, a drive root, the data folder, or a folder that holds other files. Your data lives in `%LOCALAPPDATA%\Reelhouse`, not in that folder, so updating never touches it. The plain equivalent is `dotnet publish src\Reelhouse.Web -c Release -o C:\Reelhouse\app`.

## 1a. Double-click versions of the scripts
Every script in `scripts\windows` has a `.cmd` file you can double-click instead of using PowerShell. Each opens a window with the result and waits for a key.

| Double-click | Does |
|---|---|
| `Publish-Reelhouse.cmd` | Publishes a new copy to `C:\Reelhouse\app` (stop Reelhouse first) |
| `Update-Reelhouse.cmd` | After an update: stops Reelhouse, publishes and starts it again |
| `Start-Reelhouse.cmd` / `Stop-Reelhouse.cmd` | Starts or stops Reelhouse |
| `Install-ReelhouseStartup.cmd` / `Uninstall-ReelhouseStartup.cmd` | Starts Reelhouse at sign-in, or stops doing that |
| `Install-ReelhouseBackupTask.cmd` | Nightly backup at 03:30 into the data folder |
| `Enable-ReelhouseLanAccess.cmd` / `Disable-ReelhouseLanAccess.cmd` | Windows Firewall rule for the tablet (asks for administrator permission) |

They use the default folder `C:\Reelhouse\app`. For another folder or option, use the PowerShell scripts described below.

## 1b. Stop and start Reelhouse by hand
- `.\scripts\windows\Stop-Reelhouse.ps1` stops Reelhouse (the sign-in task and any copy running from the publish folder, however it was started). `.\scripts\windows\Start-Reelhouse.ps1` starts it again, through the sign-in task if you made one, otherwise hidden with `dotnet`, and waits until `/health` answers. Both take `-PublishFolder` and `-WhatIf`. `Start-Reelhouse.ps1 -Visible` runs it in the window. The `.cmd` files next to them do the same when double-clicked.
- Stopping does not remove the sign-in task: Reelhouse starts again at the next sign-in. To stop that, run `Uninstall-ReelhouseStartup.ps1`.
- Double-clicking `Reelhouse.Web.exe` in the publish folder works too, but it keeps a console window open (closing it stops Reelhouse). Do not run it while the sign-in task is running; stop that first.

## 2. Start Reelhouse when you sign in
In PowerShell, from the repository root (no administrator rights needed):

    .\scripts\windows\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app -WhatIf   # shows what it would do
    .\scripts\windows\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app

This creates a scheduled task for your own account. It runs hidden, waits 20 seconds after sign-in, and restarts Reelhouse up to three times if it stops. Start it right away with `Start-ScheduledTask -TaskName Reelhouse`. Remove it with `.\scripts\windows\Uninstall-ReelhouseStartup.ps1`. If a script is blocked, run it with `powershell -ExecutionPolicy Bypass -File <script> ...`.

The task keeps the default address (`127.0.0.1`, this PC only) until you turn on home network access (next section).

## 2b. Open Reelhouse to your tablet or phone (home network only)
1. In Reelhouse, sign in as administrator and open **Settings > Home network access**. Turn it on.
2. Allow the port in Windows Firewall, once, for **Private** networks only. In PowerShell opened as administrator, from the repository root:

       .\scripts\windows\Enable-ReelhouseLanAccess.ps1 -WhatIf   # shows what it would do
       .\scripts\windows\Enable-ReelhouseLanAccess.ps1

   `.\scripts\windows\Disable-ReelhouseLanAccess.ps1` removes the rule again. Windows must call your home Wi-Fi a **Private** network (Settings > Network & internet > your connection > Network profile type).
3. Restart Reelhouse (close it and start it again, or sign out of Windows and in again if it starts at sign-in). Settings then shows the links to open on the tablet, such as `http://192.168.1.50:7420`.
4. In your router, make a DHCP (address) reservation for this PC so that link keeps working.

What it does: the server listens on all network adapters, but it only answers devices with a private address (192.168.x.x, 10.x.x.x, 172.16-31.x.x) and only when the web address is a private address, `localhost` or a plain machine name. Everything else gets an error, so a port forwarded by mistake still does not expose it. The switch is stored in `network.json` in the data folder; delete that file to go back to this-PC-only if the Settings page is out of reach. Logins use plain HTTP, so they can be read by others on your Wi-Fi; use a network you trust. Never forward a port on your router.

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
