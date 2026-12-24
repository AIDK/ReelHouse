using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Reelhouse.Application.Playback.Live;

/// <summary>Pure rules for live streaming: segment names, the playlist and the ffmpeg command. No I/O.</summary>
public static partial class LivePlan
{
    public const int SegmentSeconds = 6;

    /// <summary>The largest picture width sent to browsers. Wider pictures are scaled down.</summary>
    public const int MaxWidth = 1920;

    public static int SegmentCount(double durationSeconds) =>
        durationSeconds > 0 ? (int)Math.Ceiling(durationSeconds / SegmentSeconds) : 0;

    public static string SegmentName(int index) => string.Create(CultureInfo.InvariantCulture, $"seg-{index:D5}.ts");

    /// <summary>Reads a segment number from a request name such as <c>seg-00012.ts</c>. Anything else is refused.</summary>
    public static bool TryParseSegmentName(string name, out int index)
    {
        index = 0;
        var match = SegmentPattern().Match(name);
        return match.Success && int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }

    [GeneratedRegex(@"^seg-([0-9]{5})\.ts\z")]
    private static partial Regex SegmentPattern();

    /// <summary>A complete VOD playlist, so the player can seek anywhere before the segments exist.</summary>
    public static string BuildPlaylist(double durationSeconds)
    {
        var count = SegmentCount(durationSeconds);
        var text = new StringBuilder();
        text.Append("#EXTM3U\n#EXT-X-VERSION:3\n");
        text.Append(CultureInfo.InvariantCulture, $"#EXT-X-TARGETDURATION:{SegmentSeconds}\n");
        text.Append("#EXT-X-MEDIA-SEQUENCE:0\n#EXT-X-PLAYLIST-TYPE:VOD\n");

        for (var i = 0; i < count; i++)
        {
            var length = i == count - 1
                ? durationSeconds - (double)i * SegmentSeconds
                : SegmentSeconds;
            text.Append(CultureInfo.InvariantCulture, $"#EXTINF:{Math.Max(length, 0.001):0.000},\n{SegmentName(i)}\n");
        }

        text.Append("#EXT-X-ENDLIST\n");
        return text.ToString();
    }

    /// <summary>
    /// ffmpeg arguments that write segments from <paramref name="startSegment"/> onwards: H.264 video (scaled to at most
    /// 1920 wide, 8-bit) and stereo AAC from the chosen audio track. Segment numbers and timestamps continue from the
    /// start point, so a job restarted after a seek fits the same playlist.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputFolder, int startSegment, LiveSource source, bool useGpu)
    {
        var startSeconds = (long)startSegment * SegmentSeconds;
        var arguments = new List<string> { "-nostdin", "-hide_banner", "-loglevel", "error", "-y" };

        if (useGpu)
        {
            arguments.AddRange(["-hwaccel", "cuda"]);
        }

        if (startSegment > 0)
        {
            arguments.AddRange(["-ss", startSeconds.ToString(CultureInfo.InvariantCulture)]);
        }

        arguments.AddRange(["-i", inputPath, "-map", "0:v:0", "-map", string.Create(CultureInfo.InvariantCulture, $"0:a:{Math.Max(source.AudioOrdinal, 0)}")]);

        var filter = source.VideoWidth is > MaxWidth
            ? string.Create(CultureInfo.InvariantCulture, $"scale={MaxWidth}:-2,format=yuv420p")
            : "format=yuv420p";
        arguments.AddRange(["-vf", filter]);

        if (useGpu)
        {
            arguments.AddRange(["-c:v", "h264_nvenc", "-preset", "p4", "-profile:v", "high", "-rc", "vbr", "-cq", "23", "-b:v", "0", "-maxrate", "12M", "-bufsize", "24M", "-forced-idr", "1"]);
        }
        else
        {
            arguments.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "22", "-profile:v", "high", "-maxrate", "12M", "-bufsize", "24M", "-sc_threshold", "0"]);
        }

        arguments.AddRange([
            "-force_key_frames", string.Create(CultureInfo.InvariantCulture, $"expr:gte(t,n_forced*{SegmentSeconds})"),
            "-c:a", "aac", "-b:a", "192k", "-ac", "2",
            "-sn", "-dn", "-map_metadata", "-1",
            "-output_ts_offset", startSeconds.ToString(CultureInfo.InvariantCulture),
            "-f", "hls",
            "-hls_time", SegmentSeconds.ToString(CultureInfo.InvariantCulture),
            "-hls_segment_type", "mpegts",
            "-hls_list_size", "0",
            "-hls_flags", "temp_file+independent_segments",
            "-start_number", startSegment.ToString(CultureInfo.InvariantCulture),
            "-hls_segment_filename", Path.Combine(outputFolder.Replace("%", "%%", StringComparison.Ordinal), "seg-%05d.ts"),
            Path.Combine(outputFolder, string.Create(CultureInfo.InvariantCulture, $"job-{startSegment}.m3u8")),
        ]);

        return arguments;
    }

    public const string PlaylistFileName = "job-0.m3u8";

    /// <summary>
    /// ffmpeg arguments for a file whose picture plays as it is: the video is copied (no re-encoding) and only the
    /// chosen audio track becomes stereo AAC. Segments are cut at the source's own key frames, so ffmpeg writes the
    /// playlist as it goes (an event playlist) and the player can seek only within what has been made so far.
    /// </summary>
    public static IReadOnlyList<string> BuildRemuxArguments(string inputPath, string outputFolder, LiveSource source) =>
    [
        "-nostdin", "-hide_banner", "-loglevel", "error", "-y",
        "-i", inputPath,
        "-map", "0:v:0", "-map", string.Create(CultureInfo.InvariantCulture, $"0:a:{Math.Max(source.AudioOrdinal, 0)}"),
        "-c:v", "copy",
        "-c:a", "aac", "-b:a", "192k", "-ac", "2",
        "-sn", "-dn", "-map_metadata", "-1",
        "-f", "hls",
        "-hls_time", SegmentSeconds.ToString(CultureInfo.InvariantCulture),
        "-hls_segment_type", "mpegts",
        "-hls_list_size", "0",
        "-hls_playlist_type", "event",
        "-hls_flags", "temp_file",
        "-start_number", "0",
        "-hls_segment_filename", Path.Combine(outputFolder.Replace("%", "%%", StringComparison.Ordinal), "seg-%05d.ts"),
        Path.Combine(outputFolder, PlaylistFileName),
    ];

    /// <summary>
    /// Cleans the playlist ffmpeg is still writing: keeps the header and only the complete entries whose segment
    /// file exists, so a half-written line or a segment still being written is never offered to the player.
    /// Returns null when no segment is ready yet.
    /// </summary>
    public static string? SanitizeEventPlaylist(string text, Func<int, bool> segmentExists)
    {
        var lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var output = new StringBuilder();
        var i = 0;

        for (; i < lines.Length && !lines[i].StartsWith("#EXTINF", StringComparison.Ordinal); i++)
        {
            if (lines[i].Length > 0 && lines[i].StartsWith('#') && !lines[i].StartsWith("#EXT-X-ENDLIST", StringComparison.Ordinal))
            {
                output.Append(lines[i]).Append('\n');
            }
        }

        var kept = 0;
        var complete = true;
        for (; i + 1 < lines.Length; i += 2)
        {
            if (lines[i].Length == 0 || lines[i].StartsWith("#EXT-X-ENDLIST", StringComparison.Ordinal))
            {
                break;
            }

            if (!lines[i].StartsWith("#EXTINF", StringComparison.Ordinal) || !TryParseSegmentName(lines[i + 1], out var index) || !segmentExists(index))
            {
                complete = false;
                break;
            }

            output.Append(lines[i]).Append('\n').Append(lines[i + 1]).Append('\n');
            kept++;
        }

        if (kept == 0)
        {
            return null;
        }

        // The end marker is kept only when every entry was kept.
        if (complete && lines.Any(l => l.StartsWith("#EXT-X-ENDLIST", StringComparison.Ordinal)))
        {
            output.Append("#EXT-X-ENDLIST\n");
        }

        return output.ToString();
    }

    /// <summary>The last segment, counting up from <paramref name="start"/>, that exists without a gap, or start - 1.</summary>
    public static int ProducedThrough(int start, int count, Func<int, bool> exists)
    {
        var last = start - 1;
        for (var i = start; i < count && exists(i); i++)
        {
            last = i;
        }

        return last;
    }
}
