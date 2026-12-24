# Third-party notices and dependency inventory

Status: Milestone 0. No application code or packages exist yet. This file is updated with each dependency.

## Inventory

| Name | Version | Licence | Use | Runtime / build / dev | Redistributed by Reelhouse | Notes |
|---|---|---|---|---|---|---|
| .NET 10 SDK and runtime | 10.0.x (pin at implementation) | MIT (see Microsoft's licence) | Platform | Build and runtime | Via installer only (planned) | Check the licence text at implementation time |
| ASP.NET Core Identity | Matches .NET 10 | MIT | Local accounts | Runtime | Part of the framework | Milestone 2 |
| EF Core and Microsoft.Data.Sqlite | Matches .NET 10 | MIT | Persistence | Runtime | Yes (NuGet) | Milestone 1 |
| SQLite | Bundled with Microsoft.Data.Sqlite | Public domain | Database engine | Runtime | Yes (native library via NuGet) | Milestone 1 |
| Manrope | Google Fonts release (pin at implementation) | SIL OFL 1.1 | Brand font for UI and logo | Runtime (web font) | Yes, bundled locally | Milestone 1. OFL notice must accompany the font files. Source: https://github.com/googlefonts/manrope |
| FFmpeg / FFprobe | Not bundled | LGPL 2.1+ or GPL, depending on the user's build | Media probing and, later, transcoding | Runtime, user-installed | **No** | See `docs/FFMPEG_SETUP.md` |
| TMDB API | Not used yet | Free for non-commercial use with attribution (see `docs/decisions/0005-optional-metadata-tmdb.md`) | Optional metadata | Runtime, user key | No (data is fetched by the user's server) | Milestone 4. TMDB logo and non-endorsement notice required. |

## Notices

### Manrope
Manrope is licensed under the SIL Open Font License, Version 1.1. The full OFL text must be included with any distributed copy of the font files. Copyright holder and licence text are in the font's `OFL.txt` (added with the font in Milestone 1).

### FFmpeg
Reelhouse does not redistribute FFmpeg. If that changes, this section must be expanded with the exact build, its `configure` line, the source offer, and the LGPL or GPL notices required by https://ffmpeg.org/legal.html.

### TMDB
Not implemented. When implemented, display this notice in About or Credits: "This product uses the TMDB API but is not endorsed or certified by TMDB."

## Process
Before adding a dependency, record it in the table above (name, version, licence identifier, source, runtime or build or dev, redistribution, and why it is needed), as required by `docs/LICENSING_POLICY.md`.
