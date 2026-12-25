# Configuration

Reelhouse reads settings from `appsettings.json`, environment variables (prefix `Reelhouse__`), and command-line arguments. Settings are validated at startup. If a value is invalid, the server stops and logs the reason.

## Reelhouse section

| Key | Default | Safe default? | Meaning |
|---|---|---|---|
| `Reelhouse:BindAddress` | `127.0.0.1` | Yes (loopback only) | IP address to listen on. Use `127.0.0.1` for this PC only, or your LAN IP to allow home devices. Must be an IP address. |
| `Reelhouse:Port` | `7420` | Yes | TCP port. Must be 1024 to 65535 and not one of 80, 443, 5000, 5001, 8080. |
| `Reelhouse:DataFolder` | empty (`%LOCALAPPDATA%\Reelhouse`) | Yes | Folder for the database, pictures, logs and backups. If set, it must be an absolute path and must not be a media folder. |
| `Reelhouse:ScanIntervalHours` | `12` | Yes | Hours between automatic rescans of all libraries, so new files appear without pressing Scan. `0` turns it off. The first pass runs five minutes after start-up. |
| `Reelhouse:SendContentSecurityPolicy` | `true` | Yes | Sends a Content-Security-Policy header limiting pages to content from Reelhouse itself. Set to `false` only if a browser breaks. |

## Other keys

| Key | Default | Meaning |
|---|---|---|
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` | Host names the server responds to. Add your PC's name or LAN IP when you open the server to the LAN. |
| `Logging:LogLevel:*` | `Information` (`Warning` for Microsoft.AspNetCore) | Log verbosity. |

## Examples

Use the default (loopback, port 7420):
    (no changes needed)

Allow other devices on the home network: use **Settings > Home network access** (see `docs/HOME_SETUP.md`). It listens on all adapters and answers only private addresses and names. Setting `Reelhouse__BindAddress` to a non-loopback address does the same from configuration.

Choose another port:
    Reelhouse__Port=7430

## Accounts and passwords
- The first administrator is created once, at `/setup`, on first run. After that, `/setup` returns 404.
- Passwords need at least 4 characters and nothing else (no upper-case, digit or symbol rule), so they are easy to type on a phone. Five wrong attempts still lock the account for five minutes. Use a longer password if other people share your Wi-Fi.
- Five failed sign-in attempts lock the account for five minutes.
- The session lasts eight hours from the last activity. Sign-out clears it.
- Cookies are `HttpOnly` and `SameSite=Strict`. The `Secure` flag is off because the server uses plain HTTP on the LAN (ADR 0003).

## Logs, backups and starting at sign-in
Logs go to `<data folder>\logs` (daily files, 14 days kept). `Reelhouse.Web.dll backup [folder] [--keep N]` and `Reelhouse.Web.dll restore <zip>` make and restore backups. Scripts to start Reelhouse at sign-in and to schedule nightly backups are in `scripts\windows`. See `docs/HOME_SETUP.md`.

## Forgotten administrator password
Run this on the server PC, from the repository root. It asks for the user name and a new password, then exits without starting the web server:

    dotnet run --project src\Reelhouse.Web -- reset-admin

Anyone who can run this command already has access to your PC, so it is not exposed over the network.

## Libraries
- Libraries are configured in the admin page at `/admin/libraries`, not in settings files.
- A library folder must be a full path on a local or mapped drive. Network paths (`\\server\share`) are not supported yet.
- A library cannot be a drive root, a link or junction, an unreadable folder, or overlap another library or the data folder.
- Removing a library deletes only its entry in Reelhouse. Your files are never changed.

## FFmpeg
- The FFmpeg folder is stored in the database as the setting `ffmpeg.binDirectory`. It is set on `/admin/settings`, not in `appsettings.json`.
- The folder must be a full local path that contains `ffprobe.exe` and `ffmpeg.exe`. Nonfree builds are refused.
- If no folder is set, scans still find files but do not read technical details. See `docs/FFMPEG_SETUP.md`.

## Scans
- Scans start from the Scan button on `/admin/libraries` and run one at a time. Progress and Cancel are on `/admin/scans`.
- Scans never change your files. Files that disappear are marked Missing and kept in the records.
- Scans skip folders named Sample, Samples, Extras, Featurettes and Trash, and skip symbolic links and junctions.
- A scan that was running when Reelhouse stopped is marked Interrupted. Start a new scan to finish it.

## Notes
- Do not commit real settings files or secrets. `appsettings.Local.json` and `secrets.json` are ignored by Git.
- There are no secrets in Milestone 1. TMDB keys (Milestone 4) will be stored in user secrets or protected local config.
- Changing the port or bind address requires a restart.
