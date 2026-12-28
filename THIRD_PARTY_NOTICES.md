# Third-party notices and dependency inventory

Status: Milestone 1. Updated with each dependency.

## Inventory

| Name | Version | Licence | Use | Runtime / build / dev | Redistributed by Reelhouse | Notes |
|---|---|---|---|---|---|---|
| .NET 10 SDK and runtime | 10.0.x (pin latest patch at implementation) | MIT (Microsoft) | Platform | Build and runtime | Via installer only (not bundled) | Check licence text at release time |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.0 | MIT | Persistence (EF Core) | Runtime | Yes (NuGet) | Milestone 1 |
| Microsoft.Data.Sqlite | 10.0.0 | MIT | SQLite driver | Runtime (test: development) | Yes (NuGet) | Milestone 1 |
| SQLite (native library, via Microsoft.Data.Sqlite) | bundled by package | Public domain | Database engine | Runtime | Yes (native binary in NuGet package) | Milestone 1 |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.0 | MIT | Local accounts and password storage | Runtime | Yes (NuGet) | Milestone 2 |
| Microsoft.EntityFrameworkCore.Design | 10.0.0 | MIT | dotnet ef migrations (design time only) | Development only | No | Milestone 2 |
| Microsoft.Extensions.Options | 10.0.0 | MIT | Options validation | Runtime | Yes (NuGet) | Milestone 1 |
| Microsoft.Extensions.Logging.Abstractions | 10.0.0 | MIT | Logging | Runtime | Yes (NuGet) | Milestone 1 |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.0 | MIT | Database health check | Runtime | Yes (NuGet) | Milestone 1 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.0 | MIT | Integration tests | Development only | No | Milestone 1 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | Test runner | Development only | No | Milestone 1 |
| xunit | 2.9.3 | Apache-2.0 | Test framework | Development only | No | Milestone 1 |
| xunit.runner.visualstudio | 2.8.2 | MIT | Test adapter | Development only | No | Milestone 1 |
| Shrikhand (font) | Google Fonts release, file `Shrikhand-Regular.ttf`, copyright 2015 Jonny Pinhorn | SIL OFL 1.1 | Logo wordmark only | Runtime (web font) | Yes, bundled in `src/Reelhouse.Web/wwwroot/fonts/` | Licence text in `wwwroot/fonts/OFL-Shrikhand.txt`. Source: https://github.com/google/fonts (ofl/shrikhand) |
| Fraunces (font) | Google Fonts release, file `Fraunces[SOFT,WONK,opsz,wght].ttf`, copyright 2018 The Fraunces Project Authors | SIL OFL 1.1 | Headings | Runtime (web font) | Yes, bundled in `src/Reelhouse.Web/wwwroot/fonts/` | Licence text in `wwwroot/fonts/OFL-Fraunces.txt`. Source: https://github.com/google/fonts (ofl/fraunces) |
| Inter (font) | Google Fonts release, file `Inter[opsz,wght].ttf`, copyright 2020 The Inter Project Authors | SIL OFL 1.1 | Interface and body text | Runtime (web font) | Yes, bundled in `src/Reelhouse.Web/wwwroot/fonts/` | Licence text in `wwwroot/fonts/OFL-Inter.txt`. Source: https://github.com/google/fonts (ofl/inter) |
| Barlow Condensed (font) | Google Fonts release, file `BarlowCondensed-SemiBold.ttf`, copyright 2017 The Barlow Project Authors | SIL OFL 1.1 | Labels | Runtime (web font) | Yes, bundled in `src/Reelhouse.Web/wwwroot/fonts/` | Licence text in `wwwroot/fonts/OFL-BarlowCondensed.txt`. Source: https://github.com/google/fonts (ofl/barlowcondensed) |
| FFmpeg / FFprobe | Not bundled | LGPL 2.1+ or GPL, depending on the user's build | Media probing (M3, ffprobe) and transcoding (M7, planned) | Runtime, user-installed | **No** | See `docs/FFMPEG_SETUP.md` |
| hls.js (light build) | 1.7.5 | Apache-2.0 | Plays HLS live streams in browsers without native HLS (Chrome, Firefox, Zen) | Runtime (browser script) | Yes, `src/Reelhouse.Web/wwwroot/js/vendor/hls.light.min.js`, licence in `hls.js.LICENSE.txt` | Source: https://github.com/video-dev/hls.js (npm package `hls.js`). Copyright 2017 Dailymotion |
| TMDB API and TMDB logo | API terms of use (free for non-commercial use with attribution); logo from https://www.themoviedb.org/about/logos-attribution | Optional metadata (M4) | Runtime, user key | Logo only (`src/Reelhouse.Web/wwwroot/img/tmdb-logo.svg`) | Commercial use needs a TMDB licence |

## Notices

### Space Grotesk and JetBrains Mono (SIL Open Font License 1.1)
Space Grotesk: copyright 2020 The Space Grotesk Project Authors. JetBrains Mono: copyright 2020 The JetBrains Mono Project Authors. Both are licensed under the SIL Open Font License, Version 1.1. Licence texts: `src/Reelhouse.Web/wwwroot/fonts/OFL-SpaceGrotesk.txt` and `OFL-JetBrainsMono.txt`. They must accompany any distributed copy of the fonts.

### Shrikhand, Fraunces, Inter and Barlow Condensed (SIL Open Font License 1.1)
Shrikhand: copyright (c) 2015 Jonny Pinhorn. Fraunces: copyright 2018 The Fraunces Project Authors. Inter: copyright 2020 The Inter Project Authors. Barlow Condensed: copyright 2017 The Barlow Project Authors. All four fonts are licensed under the SIL Open Font License, Version 1.1. The full licence texts are in `src/Reelhouse.Web/wwwroot/fonts/OFL-Shrikhand.txt`, `OFL-Fraunces.txt`, `OFL-Inter.txt` and `OFL-BarlowCondensed.txt` and must accompany any distributed copy of the fonts. Nunito and Manrope, used earlier, are no longer bundled.

### FFmpeg
Reelhouse does not redistribute FFmpeg. The user installs it and points Reelhouse at the folder. Settings shows whether that build is GPL and refuses nonfree builds. If Reelhouse ever ships FFmpeg, expand this section with the exact build, its `configure` line, and the notices required by https://ffmpeg.org/legal.html. GPL builds carry GPL obligations for anyone who redistributes them.

### TMDB
This product uses the TMDB API but is not endorsed or certified by TMDB. The TMDB logo is from https://www.themoviedb.org/about/logos-attribution and is shown on the Credits page, smaller than the Reelhouse logo, without changes to its colour or proportions. The user supplies their own TMDB key; no key is included.

## Process
Before adding a dependency, record it here (name, version, licence identifier, source, runtime, build or dev, redistribution, and why it is needed), as required by `docs/LICENSING_POLICY.md`.
