namespace Reelhouse.Application.Scanning;

/// <summary>What the user's FFmpeg build reports about itself, read from <c>ffmpeg -version</c>.</summary>
public sealed record FfmpegBuildInfo(string Version, bool IsGpl, bool IsNonfree)
{
    private const string VersionPrefix = "ffmpeg version";

    /// <summary>Parses the output of <c>ffmpeg -version</c>. Returns null when the text does not look like FFmpeg output.</summary>
    public static FfmpegBuildInfo? Parse(string versionOutput)
    {
        if (string.IsNullOrWhiteSpace(versionOutput))
        {
            return null;
        }

        var lines = versionOutput.Split('\n');
        var first = lines[0].Trim();
        if (!first.StartsWith(VersionPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = first.Length > VersionPrefix.Length ? first[VersionPrefix.Length..].Trim() : string.Empty;
        var version = rest.Length > 0 ? rest.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0] : "unknown";
        var configuration = lines
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("configuration:", StringComparison.OrdinalIgnoreCase))
            ?? string.Empty;

        return new FfmpegBuildInfo(
            version,
            configuration.Contains("--enable-gpl", StringComparison.Ordinal),
            configuration.Contains("--enable-nonfree", StringComparison.Ordinal));
    }
}
