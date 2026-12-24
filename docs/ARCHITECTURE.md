# Reelhouse — Architecture

## Architectural style
Use a **modular monolith**. One deployable ASP.NET Core application with explicit internal boundaries. Do not introduce microservices, message brokers, Kubernetes, Redis or other infrastructure without a demonstrated need and an approved decision record.

## High-level components
- **Web/API host:** ASP.NET Core endpoints, authentication, static assets and Blazor UI.
- **Application layer:** use cases, orchestration, validation and DTOs.
- **Domain layer:** media items, libraries, users, playback state and domain rules.
- **Infrastructure layer:** SQLite persistence, filesystem access, metadata provider clients, FFmpeg process integration and logging.
- **Background work:** hosted background queues for library scans, metadata refresh and media probing. Jobs must be cancellable, observable and resumable or safely restartable.
- **Playback pipeline:** authorise media access, resolve the media file, determine supported playback mode, then stream with correct HTTP semantics or start a bounded transcoding session.

## Suggested solution layout
```text
Reelhouse.sln
├── src/
│   ├── Reelhouse.Web/             # ASP.NET Core host, Blazor UI, API endpoints
│   ├── Reelhouse.Application/     # use cases, interfaces, DTOs
│   ├── Reelhouse.Domain/          # entities and domain rules
│   └── Reelhouse.Infrastructure/  # EF Core/SQLite, filesystem, FFmpeg, providers
├── tests/
│   ├── Reelhouse.Domain.Tests/
│   ├── Reelhouse.Application.Tests/
│   └── Reelhouse.Integration.Tests/
├── docs/
├── branding/
├── scripts/
└── README.md
```
Claude may propose a better project split, but must explain why before changing this baseline.

## Important domain concepts
- MediaLibrary: configured root folder and media type.
- MediaFile: physical file path, size, timestamps, technical probe data and stable identity.
- MediaItem: logical movie or episode.
- Series, Season, Episode: TV hierarchy.
- Person/Credit/Genre: optional metadata.
- MetadataProvider: source identifier and provider-specific IDs.
- ArtworkAsset: local cached asset, source, attribution and policy/expiry metadata.
- User: local account and role.
- PlaybackProgress: position, duration, last played, completion state.
- ScanJob: status, progress, errors and timestamps.
- PlaybackSession: active stream, selected mode, resource use and cancellation token.

Avoid duplicating media files. A media item can map to one or more media files where the design supports editions or multiple parts.

## Data and filesystem rules
- Media files are user-owned content. Never move, rename, overwrite or delete them during a scan.
- Store application data, database, logs, artwork cache and transcode temp files separately from media roots.
- Persist normalized paths and use safe path resolution. Reject path traversal and paths outside configured roots.
- Do not store large video blobs in SQLite.
- Use database migrations from the start.
- Use SQLite WAL where appropriate, bounded connections, indexes for actual query patterns and short transactions.
- Design backup/restore for the database and configuration. Media files are not included in application backups by default.

## Playback requirements
- Direct Play is the preferred mode when the browser can play the source container, video codec, audio codec and subtitle arrangement.
- Do not assume that a file extension proves codec compatibility. Use FFprobe for technical inspection.
- Implement HTTP Range support correctly for seekable direct streams (206 Partial Content, Content-Range, Accept-Ranges, correct Content-Length and 416 handling).
- Stream files using bounded buffers / framework streaming primitives; never read an entire video into memory.
- Verify browser support and MIME/container behaviour in real tests.
- Transcoding is a separate, resource-limited feature. Use FFmpeg as a child process with argument-list APIs (not shell string concatenation), cancellation, timeouts, process cleanup, bounded concurrency and per-session temp directories.
- HLS is a candidate for transcoding output, not a requirement for initial Direct Play.
- Track playback progress periodically and on lifecycle events; avoid a database write on every playback tick.
- Subtitle support must be evaluated by format and browser capability. Do not promise universal support before testing.

## Metadata provider boundary
Define an internal `IMetadataProvider` (or equivalent) abstraction. Provider-specific models must not leak into domain entities or UI components. Include:
- Search and match candidates.
- Fetch details, cast/crew and artwork references.
- Provider attribution requirements.
- Rate-limit handling and retries with backoff.
- Cancellation and timeouts.
- Cache policy that follows provider terms.
- Manual matching and local NFO/artwork fallback.
No metadata provider may be mandatory for playback.

## Security baseline
- LAN-only by default, bound to an explicitly configured interface/address where practical.
- Do not automatically open router ports, configure UPnP, create tunnels or expose public endpoints.
- First-run administrator setup must be safe and one-time.
- Passwords must be hashed with a current, framework-supported password hasher; never store plaintext passwords.
- Use secure, random authentication cookies, CSRF protections where relevant, and sensible session expiry.
- Authorise every API, artwork and media endpoint.
- Do not expose raw filesystem paths to unauthorised clients.
- Store API keys and secrets in user secrets or protected local configuration; never commit them.
- Validate all user-supplied paths and metadata inputs.
- Keep dependencies patched and run dependency/licence audits.

## Performance principles
- Measure before optimising.
- Paginate and filter server-side.
- Use asynchronous I/O for filesystem, network and database operations.
- Avoid N+1 database queries.
- Cache small metadata and artwork thumbnails with explicit invalidation and provider-compliant retention.
- Generate thumbnails/poster variants off the request path.
- Bound background scan concurrency and transcoding concurrency.
- Do not run expensive library scans on every page request or app startup unless explicitly configured.
- Expose diagnostics: scan duration, queue length, active streams, FFmpeg process count and resource usage where feasible.

## Architecture decision records
For material decisions, create `docs/decisions/NNNN-title.md` with context, options, decision, consequences and date. Do not silently change foundational technology or introduce paid dependencies.
