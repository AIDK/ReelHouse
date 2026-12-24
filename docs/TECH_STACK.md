# Reelhouse — Technology Stack

## Baseline
- Runtime/framework: **.NET 10 LTS**, latest supported patch at implementation time.
- Backend: ASP.NET Core.
- UI: Blazor Web App, with the rendering/interactivity mode chosen deliberately and documented. Keep video playback in browser-native HTML5 media elements where possible.
- Database: SQLite.
- ORM/data access: evaluate EF Core SQLite for maintainability; use targeted SQL only where profiling justifies it.
- Media inspection and processing: FFmpeg / FFprobe, invoked as external processes initially.
- Logging: Microsoft.Extensions.Logging with structured console/file provider selected after licence review.
- Tests: xUnit or NUnit, plus ASP.NET Core integration tests and browser-based end-to-end tests when the UI exists.
- Frontend assets: prefer locally bundled, permissively licensed assets; avoid mandatory third-party CDNs.

## Why .NET 10 LTS
.NET 10 is an active Long Term Support release with support currently scheduled through 14 November 2028. Use the latest servicing patch available when the project is created. Re-check the official support policy before implementation and record the selected SDK/runtime in `global.json` and documentation.
Official policy: https://dotnet.microsoft.com/en-us/platform/support/policy

.NET 11 is newer and is Standard Term Support (STS). Microsoft's support page (checked 2026-12-24) lists the same end-of-support date, 14 November 2028, for both .NET 10 and .NET 11, so the support window is not by itself a reason to avoid .NET 11. The reason to stay on .NET 10 is that it is the LTS line the project approved (see docs/decisions/0001-dotnet-10-lts.md). Re-check the support page at implementation time.

## Blazor decision
Use Blazor for the administrative and library UI. Do not force video playback into a custom .NET player. Use a semantic HTML `<video>` element and browser-native controls initially, then add a custom accessible player UI only after basic playback is proven.

Claude must document the selected Blazor render mode and the implications for authentication, server resource use and interactive navigation before implementation.

## FFmpeg
Use FFmpeg/FFprobe as external tools initially rather than embedding native libraries. This isolates process failures and simplifies deployment. Detect the installed version and capabilities at startup. Do not assume a particular codec is available.

FFmpeg licensing varies by build configuration. Its official legal page explains that the default is LGPL, while optional GPL components can change the licensing obligations. Audit the exact binary/build and included codecs; do not redistribute an unknown build.
Official legal page: https://ffmpeg.org/legal.html

## Metadata
TMDB may be offered as an optional provider. Its API is free for non-commercial use subject to its terms and attribution requirements. The application must display required attribution and the required non-endorsement notice. Do not describe TMDB data or artwork as open-source or public domain. Users must supply their own API credentials; do not embed a shared key.
Official docs:
- https://developer.themoviedb.org/docs/getting-started
- https://developer.themoviedb.org/docs/faq

Metadata must remain optional. Local NFO files, embedded tags, manual matching and user-supplied artwork should be supported as fallback paths.

## Dependency policy
- Prefer MIT, Apache-2.0, BSD, ISC, public-domain and other well-understood licences where practical.
- LGPL/GPL/AGPL dependencies require explicit review and documentation before adoption.
- Avoid dependencies with unclear, source-available, non-commercial-only or paid-runtime terms unless the user approves.
- No package should be added only for convenience if the framework already provides the functionality.
- Pin versions centrally and keep a software bill of materials / dependency inventory.
