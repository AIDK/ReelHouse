# 0004: FFmpeg and FFprobe as user-installed external tools

- Date: 2026-12-24
- Status: Accepted

## Context
Milestone 3 needs FFprobe for technical inspection. Milestone 7 needs FFmpeg for transcoding. FFmpeg's licence depends on the exact build. Public Windows builds are often GPL, which would bring GPL duties if we redistributed one.

## Options
1. Bundle an FFmpeg build with Reelhouse. Requires an LGPL-only build we compile ourselves, plus source offer, notices, config line, and ongoing security rebuilds. Codec patent questions also apply in some regions.
2. The user installs FFmpeg and sets its path in Reelhouse. Reelhouse detects the version and build at startup.

## Decision
Option 2. Reelhouse never redistributes FFmpeg. Setup guidance is in `docs/FFMPEG_SETUP.md`. Reelhouse calls FFprobe and FFmpeg only through `ProcessStartInfo.ArgumentList`.

## Consequences
- The user must install FFmpeg before scans can probe files. Scans must report a clear error if it is missing, and playback of files that need probing must fail gracefully.
- Build licence is the user's responsibility for their own install. Reelhouse records the detected build in diagnostics.
- Revisit in Milestone 7 only with a new ADR.
