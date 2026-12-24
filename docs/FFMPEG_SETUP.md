# FFmpeg setup (user-installed)

Reelhouse uses FFprobe to read media files and, in a later milestone, FFmpeg to transcode them. Reelhouse does not ship FFmpeg. You install it yourself and tell Reelhouse where it is.

## 1. Get a build
- Start from the official download page: https://ffmpeg.org/download.html. It links to builds from third parties.
- Choose a Windows 64-bit build. Use the "essentials" package unless you know you need more.
- Many common Windows builds are GPL-licensed, because they include GPL libraries. That is fine for your own personal use. It matters only if you redistribute the build.

## 2. Check the build
Open a terminal and run:

    ffmpeg -version

Look at the `configuration:` line:
- `--enable-gpl` means the build is GPL. Acceptable for personal use. Reelhouse shows this on the Settings page.
- `--enable-nonfree` must not appear. Reelhouse refuses nonfree builds.
- Confirm `ffprobe -version` works from the same folder.

## 3. Install
1. Unpack the build to a folder, for example `C:\Tools\ffmpeg\bin`.
2. Do not put FFmpeg inside a media library folder.
3. Keep `ffmpeg.exe` and `ffprobe.exe` in the same folder.

## 4. Point Reelhouse at it
1. Sign in and open Settings (`/admin/settings`).
2. Enter the full path to the folder, such as `C:\Tools\ffmpeg\bin`, and save.
3. Reelhouse checks that the folder holds both tools, runs `ffmpeg -version`, and shows the build and whether it is GPL. A nonfree build is refused.
- Use a local or mapped drive. Network (UNC) folders are not supported.
- Reelhouse runs the tools with argument lists, not shell commands.

## Troubleshooting
- "The folder must contain both ffprobe and ffmpeg": check the path and that both `.exe` files are in that folder.
- "ffmpeg -version did not run": the build may be damaged or blocked by Windows. Run the command yourself in a terminal to see the error.
- A scan finishes but shows no technical data: FFprobe is missing or failed. Check the scan's probe failures on `/admin/scans`.
- Do not add FFmpeg to your PATH solely for Reelhouse if other tools already use a different build. Setting the path in Reelhouse avoids conflicts.
