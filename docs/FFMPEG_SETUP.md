# FFmpeg setup (user-installed)

Reelhouse uses FFprobe to read media files and, in a later milestone, FFmpeg to transcode them. Reelhouse does not ship FFmpeg. You install it yourself and tell Reelhouse where it is.

This guide describes the steps. The exact setting name in Reelhouse is set in Milestone 3, and this file will be updated then.

## 1. Get a build
- Start from the official download page: https://ffmpeg.org/download.html. It links to builds from third parties.
- Choose a Windows 64-bit build. Use the "essentials" package unless you know you need more.
- Note that many common Windows builds are GPL-licensed, because they include GPL libraries. That is fine for your own personal use. It matters only if you redistribute the build.

## 2. Check the build
Open a terminal and run:

    ffmpeg -version

Look at the `configuration:` line:
- `--enable-gpl` means the build is GPL. Acceptable for personal use. Reelhouse will show this in diagnostics.
- `--enable-nonfree` must not appear. Reelhouse does not support nonfree builds.
- Confirm `ffprobe -version` works from the same folder.

## 3. Install
1. Unpack the build to a folder, for example `C:\Tools\ffmpeg\bin`.
2. Do not put FFmpeg inside a media library folder.
3. Keep `ffmpeg.exe` and `ffprobe.exe` in the same folder.

## 4. Point Reelhouse at it (from Milestone 3)
- Enter the folder path in the Reelhouse admin settings. Reelhouse checks that both tools run and reports their version and build.
- Use the full path. Reelhouse runs the tools with argument lists, not shell commands.

## Troubleshooting
- "FFprobe not found": check the path and that `ffprobe.exe` is in that folder.
- A scan finishes but shows no technical data: FFprobe is missing or failed. Check Reelhouse's scan errors.
- Do not add FFmpeg to your PATH solely for Reelhouse if other tools already use a different build. Setting the path in Reelhouse avoids conflicts.
