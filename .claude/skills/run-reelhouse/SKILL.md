---
name: run-reelhouse
description: Build, run, start, test and screenshot the Reelhouse Blazor media-library web app (.NET 10) on Linux. Use to see a UI change working in the real app, drive setup/login/libraries/scans with Playwright, or run the test suite.
---

# Run Reelhouse

Reelhouse is a Blazor Interactive Server app (plain HTTP, `127.0.0.1:7420`). The target host is Windows, but it builds and runs fine on Linux. Agent path: `server.sh` starts it with a throwaway data folder, `driver.mjs` drives it with Playwright and saves screenshots. Paths below are relative to the repo root.

## Prerequisites
```bash
apt-get install -y dotnet-sdk-10.0     # Ubuntu 24.04 feed gives 10.0.116, satisfies global.json (10.0.100, rollForward)
```
Chromium + Playwright are preinstalled (`/opt/node22/lib/node_modules/playwright`). FFmpeg is NOT needed: without it scans still add files, probing is just skipped.

## Build
```bash
dotnet build Reelhouse.sln --no-incremental     # ~35s, 0 errors (many CA1707 warnings are normal)
```

## Run (agent path)
```bash
.claude/skills/run-reelhouse/server.sh start     # fresh /tmp/rh-data, log in /tmp/rh.log, waits for /health
node .claude/skills/run-reelhouse/driver.mjs     # screenshots -> /tmp/rh-shots/{1-setup,2-home,3-libraries,4-scans}.png
.claude/skills/run-reelhouse/server.sh stop
```
The driver creates admin `admin` / `Correct-Horse-9!battery`, adds a Movies library at `/tmp/rh-media/movies` (two dummy files), clicks Scan, and prints the scans table (expect `Completed ... 2 2 0 0 0 0`). Look at the PNGs with Read. To drive other pages, copy the driver and change the middle; form fields have stable ids (`#setup-user`, `#login-user`, `#library-name`, `#library-kind`, `#library-path`, ...).

## Run (human path)
`dotnet run --project src/Reelhouse.Web`, open http://127.0.0.1:7420, data in `%LOCALAPPDATA%\Reelhouse`. Set `Reelhouse__DataFolder` to avoid touching real data.

## Test
```bash
dotnet test Reelhouse.sln --no-build
```
On Linux expect exactly 1 failure: `LibraryPathValidatorTests.NetworkPath_Fails` (UNC path logic is Windows-only). Everything else passes (103 + 26 + domain tests).

## Gotchas
- `apt`'s `dotnet-install.sh` / `builds.dotnet.microsoft.com` is blocked by the egress proxy; use apt.
- Imports of `playwright` from an ESM `.mjs` ignore `NODE_PATH`; the driver uses `createRequire('/opt/node22/lib/node_modules/')`.
- Blazor Server needs the SignalR circuit up before forms work: the driver waits for `networkidle` plus 500 ms after each navigation. Without that, fills/clicks are silently lost.
- `/` redirects to `/login` before any admin exists, but `/setup` works; `/setup` returns 404 once an admin exists, so the driver checks for `#setup-title` first. `server.sh start` wipes `/tmp/rh-data` so setup is always fresh.
- `dotnet run` forks a child process; `server.sh stop` kills the whole process group (a plain `kill` of the pid leaves the server on 7420).
- Port 7420 must be free; the app refuses to start if the port is taken.
- The nav bar has no link to `/admin/scans` or `/admin/settings`; go to the URL directly.
