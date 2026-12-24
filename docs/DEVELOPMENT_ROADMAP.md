# Reelhouse — Development Roadmap

Work one milestone at a time. Do not start the next milestone until the current milestone's acceptance criteria pass and the user approves progression.

## Milestone 0 — Discovery and architecture
Deliver:
- Confirm assumptions and first-release scope.
- Review current supported .NET version and packages.
- Confirm Blazor render mode and authentication approach.
- Review FFmpeg deployment/licensing approach.
- Review metadata provider terms and attribution.
- Create architecture decision records.
- Create initial solution and documentation skeleton only if approved.

Acceptance:
- User understands the architecture and trade-offs.
- No unresolved paid dependency or licensing blocker.
- No feature implementation beyond agreed scaffolding.

## Milestone 1 — Foundation
Deliver:
- Solution/project structure.
- Configuration and options validation.
- ASP.NET Core host.
- SQLite connection and first migration.
- Structured logging and exception handling.
- Health/status endpoint.
- Basic branded shell using supplied Reelhouse assets.
- Automated unit and integration test projects.

Acceptance:
- App starts reliably on Windows 11.
- Database is created/migrated safely.
- No secrets committed.
- Basic tests pass.
- Setup instructions are documented.

## Milestone 2 — First-run setup and media folders
Deliver:
- One-time administrator setup.
- Local authentication.
- Configure one or more media roots.
- Validate path access and permissions.
- Store settings safely.
- Admin UI to view and manage configured libraries.

Acceptance:
- Unauthenticated users cannot access protected app routes or APIs.
- Paths outside configured roots cannot be accessed.
- Removing a library configuration never deletes media.

## Milestone 3 — Library scanning and media probing
Deliver:
- Background scan queue.
- Recursive scanning with exclusions and cancellation.
- File identity and change detection.
- FFprobe technical inspection.
- Movie and episode candidate records without mandatory online metadata.
- Scan progress, errors and history UI.

Acceptance:
- Large scans do not freeze the UI.
- Interrupted scans can safely restart.
- Duplicate scans do not create duplicate records.
- Source files remain unchanged.
- Memory and concurrency are bounded.

## Milestone 4 — Metadata and artwork
Deliver:
- Provider abstraction.
- Optional TMDB integration, if user configures credentials.
- Search, match, confirm and refresh flows.
- Local NFO and artwork fallback.
- Artwork cache and thumbnail generation.
- Attribution / credits page.

Acceptance:
- Playback and browsing of locally identified media work with no provider configured.
- Provider errors do not break the library.
- Rate limits, attribution and current terms are respected.
- Manual corrections survive rescans.

## Milestone 5 — Library browsing UI
Deliver:
- Movies and TV Shows landing pages.
- Poster grids and responsive layouts.
- Details pages, series/season/episode navigation.
- Search, sorting and filters.
- Recently Added.
- Loading, empty and error states.

Acceptance:
- Server-side pagination for large libraries.
- No full-library payload sent on every navigation.
- Artwork is cached and resized appropriately.
- UI works at desktop and tablet widths; mobile browser layout is tested.

## Milestone 6 — Direct Play and playback progress
Deliver:
- Authenticated media endpoint.
- Correct HTTP Range support.
- Browser HTML5 playback.
- Seek, pause and resume.
- Playback progress persistence.
- Continue Watching and watched state.

Acceptance:
- Test multiple containers/codecs in target browsers.
- Seeking works after initial load.
- Video files are streamed, not loaded wholly into memory.
- Every stream request is authorised.
- Progress writes are throttled and resilient.

## Milestone 7 — Transcoding
Deliver:
- Capability decision logic.
- FFmpeg process manager.
- One supported transcode output path (choose after browser compatibility tests).
- Hardware acceleration capability detection.
- Session cancellation and cleanup.
- Resource limits and concurrency controls.

Acceptance:
- Direct Play remains preferred.
- Failed transcodes do not leave orphan processes/files.
- CPU/GPU use is observable.
- Concurrent sessions are bounded.
- Software fallback works when GPU acceleration is unavailable.

## Milestone 8 — Hardening and home deployment
Deliver:
- Windows startup/service approach.
- Backup and restore.
- LAN binding and firewall guidance.
- Diagnostics and log rotation.
- Security review.
- Performance test report.
- User documentation.

Acceptance:
- No public exposure is enabled by default.
- Restore procedure is tested.
- App survives restart and interrupted scans.
- Representative simultaneous playback tests pass on target hardware.
