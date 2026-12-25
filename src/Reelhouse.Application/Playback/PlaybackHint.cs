namespace Reelhouse.Application.Playback;

/// <summary>
/// A plain-language warning when a file probably will not play in a web browser. Pure rules over what
/// the scan recorded; browsers differ, so this only warns and never blocks playback.
/// </summary>
public static class PlaybackHint
{
    private static readonly string[] GoodContainers = ["mp4", "mov", "matroska", "webm"];
    private static readonly string[] GoodVideo = ["h264", "vp8", "vp9", "av1"];
    private static readonly string[] GoodAudio = ["aac", "mp3", "opus", "vorbis", "flac"];

    /// <summary>True when the file has an audio stream in a codec browsers often cannot decode, so it is worth checking.</summary>
    public static bool AudioNeedsCheck(string? audioCodec, int audioStreamCount) =>
        audioStreamCount > 0
        && !string.IsNullOrWhiteSpace(audioCodec)
        && !GoodAudio.Contains(audioCodec, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True when the video or container is not one every browser plays (H.264 in MP4), so the page should ask
    /// the browser before playing the original.
    /// </summary>
    public static bool VideoNeedsCheck(string? container, string? videoCodec) =>
        !string.IsNullOrWhiteSpace(videoCodec)
        && !(string.Equals(videoCodec, "h264", StringComparison.OrdinalIgnoreCase)
            && container is not null
            && container.Contains("mp4", StringComparison.OrdinalIgnoreCase));

    public static string? For(string? container, string? videoCodec, string? audioCodec, int audioStreamCount)
    {
        var problems = new List<string>();

        if (!string.IsNullOrWhiteSpace(container)
            && !GoodContainers.Any(c => container.Contains(c, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"the file type ({FirstName(container)})");
        }

        if (!string.IsNullOrWhiteSpace(videoCodec)
            && !GoodVideo.Contains(videoCodec, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add($"the video format ({videoCodec})");
        }

        var audioProblem = false;
        if (audioStreamCount > 0 && !string.IsNullOrWhiteSpace(audioCodec)
            && !GoodAudio.Contains(audioCodec, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add($"the audio format ({audioCodec})");
            audioProblem = true;
        }

        if (problems.Count == 0)
        {
            return null;
        }

        var what = string.Join(" and ", problems);
        return audioProblem && problems.Count == 1
            ? $"Most browsers can't play {what}, so this may play without sound. If it does, Reelhouse converts it while you watch."
            : $"Your browser may not be able to play {what} as it is. If it does not start, Reelhouse converts it while you watch.";
    }

    private static string FirstName(string container)
    {
        var comma = container.IndexOf(',', StringComparison.Ordinal);
        return comma > 0 ? container[..comma] : container;
    }
}
