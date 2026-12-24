# Reelhouse — Project Brief

## Product summary
Reelhouse is a self-hosted personal media server for a home network. It centralises a user's legally obtained movie and television library and lets authorised devices browse and stream that library over the LAN without copying files between devices.

Reelhouse is an original product with a Plex-inspired browsing experience. It must not copy Plex branding, proprietary assets, screen layouts pixel-for-pixel, or protected product identity.

## Product goals
1. Store media in user-controlled folders on the server PC or attached storage.
2. Let users browse movies and TV shows through a polished, responsive web UI.
3. Stream media to supported devices on the home network.
4. Prefer Direct Play and avoid unnecessary transcoding.
5. Track users, playback progress, watched state and Continue Watching.
6. Retrieve optional metadata and artwork from compliant providers, while preserving local operation if providers are unavailable.
7. Remain usable without subscriptions, paid APIs, mandatory cloud hosting or cloud storage.
8. Be maintainable by a single developer and approachable for incremental Claude Code development.

## Initial assumptions (confirm before implementation)
- Host OS: Windows 11.
- Initial network scope: home LAN only; no public internet exposure or remote access in the first release.
- Initial media types: movies and TV shows.
- First client: modern desktop web browser. Other device support should be designed for but not promised until tested.
- Initial database: SQLite.
- Initial deployment: one self-hosted server process on the user's PC.
- The server PC has a Ryzen 9 5900X, RTX 3080 10GB and 16GB RAM. Treat this as a target test machine, not a hard-coded requirement.
- The PC may also be used interactively and connected to a TV over HDMI; the server must not monopolise resources.

Claude must surface these assumptions in its initial plan and ask for confirmation only where a decision blocks a safe architectural choice. Do not silently expand scope.

## Non-goals for the first release
- Public internet / remote streaming.
- Mobile native applications.
- Smart TV native applications.
- Music, photos, live TV, DVR, games, downloads or social features.
- Automated downloading of media.
- DRM circumvention or playback of content the user is not authorised to access.
- Multi-server clustering or microservices.
- Paid metadata or artwork services.

## Core user journeys
1. First-run setup: open the server locally, create the administrator account, configure one or more media folders, and choose metadata settings.
2. Library scan: scan in the background, identify files, report progress, and allow the UI to remain responsive.
3. Browse: open Movies or TV Shows, search, filter, and view details.
4. Playback: select a title, start playback, seek, pause/resume, and return later to Continue Watching.
5. Library maintenance: rescan, refresh metadata, correct a match, hide an item, or remove a folder without deleting media files.
6. Administration: view server status, configured paths, scan history, playback sessions and logs.

## Product quality attributes
- Reliability: interrupted scans and playback sessions must not corrupt the library database.
- Performance: paginate large libraries, use thumbnails/poster sizes appropriately, cache carefully, and avoid loading media files into application memory.
- Security: authenticate users, authorise every media request, protect secrets, validate filesystem paths and avoid exposing arbitrary file access.
- Privacy: no telemetry or external requests except explicitly configured metadata providers and updates.
- Accessibility: keyboard support, visible focus, semantic controls, readable contrast and captions/subtitle controls where supported.
- Operability: structured logs, health/status page, clear errors and backup/restore guidance.
