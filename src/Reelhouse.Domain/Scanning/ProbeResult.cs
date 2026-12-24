namespace Reelhouse.Domain.Scanning;

/// <summary>Technical facts from FFprobe. Only what the library needs; no raw output is kept.</summary>
public sealed record ProbeResult(
    string? Container,
    double? DurationSeconds,
    string? VideoCodec,
    int AudioStreamCount,
    int SubtitleStreamCount,
    string? AudioCodec = null);
