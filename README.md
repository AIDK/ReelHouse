# Reelhouse

A self-hosted personal media library for movies and TV shows, for your home network.

## What it does
- Scans your movie and TV folders and builds a library you browse in a web browser, on your PC or on a tablet or phone at home.
- Plays your files in the browser, converting video or sound on the fly when the browser cannot play them (needs FFmpeg).
- Remembers where you stopped, shows Continue Watching and the next episode, and supports subtitles and audio track choice.
- Optionally fetches posters, summaries, genres and episode details from TMDB with your own free key, and uses local NFO files and pictures next to your media when present.
- Your media files are never changed (the one exception is when an administrator chooses to remove a title and its files from the admin pages).

## A look at it
The titles and pictures below are made-up demo content, not a real library.

**Home.** A rotating hero, Continue Watching, and what was added recently.

![Home page with a rotating hero, Continue Watching and Recently added](docs/images/home.jpg)

**Movie details.** Summary, one-press play or resume, and the file's technical details.

![Movie details page with poster, summary and technical strip](docs/images/movie.jpg)

**Shows and episodes.** Episode cards with progress, so you can pick up where you stopped.

![Show page with season and episode cards](docs/images/show.jpg)

**Player.** The picture fills the screen, and the title bar fades away when nothing is happening.

![Player filling the screen with the title bar and video controls](docs/images/player.jpg)

## Quick start (Windows 11)
You need Windows 11 and about 15 minutes. Reelhouse runs only on your home network and is never opened to the internet.

1. **Install the .NET 10 SDK** from https://dotnet.microsoft.com/download and check it in PowerShell with `dotnet --version`.
2. **Get Reelhouse.** Clone or download this repository, then open PowerShell in its folder.
3. **Install FFmpeg (recommended).** It reads file details and converts video or sound the browser cannot play. Follow `docs/FFMPEG_SETUP.md` (a 5 minute job). Reelhouse does not include FFmpeg.
4. **Publish and start it:**

       .\scripts\windows\Publish-Reelhouse.ps1
       cd C:\Reelhouse\app
       dotnet .\Reelhouse.Web.dll

   Leave that window open. (To just try it without publishing: `dotnet run --project src/Reelhouse.Web`.)
5. **Create your administrator account.** Open http://127.0.0.1:7420 in a browser. You land on a setup page that works once. Any password of at least 4 characters works (short ones are easy on a phone, but anyone on your Wi-Fi could guess them, so use a longer one if others share it).
6. **Add your libraries.** Open **Libraries** in the admin menu, give each a name, choose Movies or TV Shows, and enter the full folder path, such as `D:\Media\Movies`. Keep movies and shows in separate libraries. Then press **Scan** (rescans also run by themselves every 12 hours).
7. **Tell Reelhouse where FFmpeg is.** Open **Settings**, enter the folder that holds `ffmpeg.exe` and `ffprobe.exe` (for example `C:\Tools\ffmpeg\bin`), and save.
8. **Optional, for posters and summaries:** create a free account at https://www.themoviedb.org, copy your API Read Access Token from its API settings page, and paste it under **Settings > TMDB**. Then open a library's items page and press **Match automatically**. Titles it is unsure about are left for you to match by hand.
9. **Watch.** Open **Movies** or **Shows** from the top menu and press play. Choose users for family members under **Users** (they cannot change settings or remove titles).

### Make it start by itself and reach it from a tablet
- **Start at sign-in:** `.\scripts\windows\Install-ReelhouseStartup.ps1 -PublishFolder C:\Reelhouse\app`
- **Tablet or phone on the same Wi-Fi:** turn on **Settings > Home network access**, run the firewall script once as administrator, restart Reelhouse, and open the address Settings shows. Details are in `docs/HOME_SETUP.md`.
- **Backups:** `docs/HOME_SETUP.md` also covers nightly backups, restoring, and logs.
- **Prefer double-clicking?** Every script in `scripts\windows` has a `.cmd` version (see `docs/HOME_SETUP.md`), including `Update-Reelhouse.cmd`, which stops, publishes and starts Reelhouse after an update.
- **Stop and start:** `.\scripts\windows\Stop-Reelhouse.ps1` turns it off and `.\scripts\windows\Start-Reelhouse.ps1` starts it again in the background (or double-click `Stop-Reelhouse.cmd` and `Start-Reelhouse.cmd` in the same folder). Use `Start-Reelhouse.ps1 -Visible` to see its messages in the window.
- **Double-clicking `Reelhouse.Web.exe`** in `C:\Reelhouse\app` also works. It opens a console window that must stay open, and closing it stops Reelhouse. Run only one copy at a time: if the sign-in task is already running it, stop that first with `Stop-Reelhouse.ps1`.
- **Update later:** pull the latest code and run `.\scripts\windows\Publish-Reelhouse.ps1 -Restart` (it stops, publishes and starts again). Your data is kept.
- **Forgot the administrator password:** in `C:\Reelhouse\app` run `dotnet .\Reelhouse.Web.dll reset-admin` on the PC.

### Something not working?
- The page does not open: check http://127.0.0.1:7420/health says `Healthy` and the PowerShell window is still open (or the startup task is running).
- Nothing shows after adding a library: press Scan and watch progress under Scans. The folder must be a full local or mapped drive path.
- Video will not play or has no sound: check FFmpeg is set under Settings. Logs are in `%LOCALAPPDATA%\Reelhouse\logs`.

## Requirements
- Windows 11 (the target host).
- .NET 10 SDK. `global.json` pins the 10.0 feature band and rolls forward to the latest patch.
- Recommended: FFmpeg and FFprobe, user-installed. See `docs/FFMPEG_SETUP.md`.

## For developers
Build and test from the repository root:

    dotnet build Reelhouse.sln --no-incremental
    dotnet test Reelhouse.sln --no-build

Tests use temporary folders and never touch real media or your real data. Run from source with `dotnet run --project src/Reelhouse.Web`.

- The server listens only on `127.0.0.1` port `7420` by default (a dedicated port that avoids 80, 443, 5000, 5001 and 8080). Change it with `Reelhouse__Port`.
- Health check: http://127.0.0.1:7420/health.
- Data (database, pictures, logs, settings) is stored in `%LOCALAPPDATA%\Reelhouse` unless `Reelhouse:DataFolder` is set. The data folder must never be a media folder.

### Database schema

`dotnet run --project tools/Reelhouse.SchemaDocs` (or `/db-schema` in Claude Code) writes `docs/schema/schema.md`, every table with its types, constraints, keys, indexes, triggers and sample rows, and `docs/schema/schema.html`, an interactive diagram. Both hold real library data and are git-ignored.

## Local network access
Reelhouse answers on this PC only by default. To use it from a tablet or phone at home, turn on **Settings > Home network access** and follow "Open Reelhouse to your tablet or phone" in `docs/HOME_SETUP.md` (a one-time Windows Firewall rule for Private networks, then a restart). Only devices on your home network are answered. Logins over plain HTTP are visible to other devices on the same network. See `docs/decisions/0003-local-accounts-lan-http.md`. Do not forward ports or expose Reelhouse to the internet.

## Home setup
Start at sign-in, nightly backups, restore and logs: see `docs/HOME_SETUP.md`. Security notes: `docs/SECURITY_REVIEW.md`.

## Configuration
See `docs/CONFIGURATION.md`.

## Documentation
- `MASTER_PROMPT.md` and `docs/`: project brief, architecture, roadmap, and standards.
- `docs/decisions/`: architecture decision records.
- `THIRD_PARTY_NOTICES.md`: dependencies and licences.
- `branding/`: logo, icon, palette, and guidelines.
