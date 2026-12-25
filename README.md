# Reelhouse

A self-hosted personal media library for movies and TV shows, for your home network.

## Status
Milestone 3 (library scanning and media probing): scans add and mark files, FFprobe reads technical details, and admins can start, watch and cancel scans. Playback comes later.

## Requirements
- Windows 11 (the target host).
- .NET 10 SDK. `global.json` pins the 10.0 feature band and rolls forward to the latest patch.
- Optional: FFmpeg and FFprobe, user-installed, used to read technical details of media files. See `docs/FFMPEG_SETUP.md`.

## Build and test
From the repository root:

    dotnet build Reelhouse.sln --no-incremental
    dotnet test Reelhouse.sln --no-build

Tests use temporary folders and never touch real media or your real data.

## Run
    dotnet run --project src/Reelhouse.Web

Then open http://127.0.0.1:7420 in a browser on the same PC.

- The server listens only on `127.0.0.1` port `7420` by default. Port 7420 is a dedicated default so it does not clash with common development ports (80, 443, 5000, 5001, 8080). Change it in `src/Reelhouse.Web/appsettings.json`, or override with `Reelhouse__Port`.
- Health check: http://127.0.0.1:7420/health returns `Healthy` when the database is reachable.
- Data (database `reelhouse.db`) is stored in `%LOCALAPPDATA%\Reelhouse` unless `Reelhouse:DataFolder` is set. The data folder must never be a media folder.

## First run
1. Start the server (see Run below), then open http://127.0.0.1:7420. You are sent to `/setup`.
2. Create the administrator account. This page is available once.
3. Add a library at `/admin/libraries`: give it a name, choose Movies or TV Shows, and enter a full path to a local or mapped folder.
4. Optional: set the FFmpeg folder at `/admin/settings`, then start a scan from `/admin/libraries`. Progress is on `/admin/scans`.

If you forget the administrator password, run `dotnet run --project src\Reelhouse.Web -- reset-admin` on the PC.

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
