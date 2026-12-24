using System.Globalization;
using System.Text.RegularExpressions;

namespace Reelhouse.Application.Playback.Conversion;

/// <summary>Pure rules for the audio conversion cache and the ffmpeg command. No I/O.</summary>
public static partial class ConversionRules
{
    public const long DefaultMaxCacheBytes = 20L * 1024 * 1024 * 1024;

    /// <summary>Space that must stay free after a conversion, on top of the copy itself.</summary>
    public const long FreeSpaceMargin = 512L * 1024 * 1024;

    public static readonly TimeSpan MaxRunTime = TimeSpan.FromHours(2);

    /// <summary>A safe size estimate for the copy: the source plus 384 kbit/s of audio with some headroom.</summary>
    public static long EstimateBytes(long sourceBytes, double? durationSeconds) =>
        sourceBytes + (long)(Math.Max(durationSeconds ?? 0, 0) * 384_000 / 8 * 1.1);

    /// <summary>
    /// Version of how copies are made. It is part of every key, so a change in how the audio track is chosen
    /// makes older copies unused (they age out of the cache) instead of being served with the wrong track.
    /// 2 = the English track is chosen; 1 (no suffix) always took the first track.
    /// </summary>
    public const int Version = 2;

    /// <summary>Cache key for a file as it is now. A changed file (size or write time) gets a new key.</summary>
    public static string KeyFor(Guid fileId, long sizeBytes, DateTime lastWriteUtc) =>
        string.Create(CultureInfo.InvariantCulture, $"{fileId:N}-{sizeBytes}-{lastWriteUtc.Ticks}-v{Version}");

    public static bool IsValidKey(string key) => KeyPattern().IsMatch(key);

    /// <summary>The 32 hex digits of the file id at the start of a key, or null.</summary>
    public static string? FileIdPart(string key) => IsValidKey(key) ? key[..32] : null;

    [GeneratedRegex(@"^[0-9a-f]{32}-[0-9]{1,19}-[0-9]{1,19}(-v[0-9]{1,3})?\z")]
    private static partial Regex KeyPattern();

    /// <summary>
    /// The arguments for converting one audio stream (counted among the audio streams, from 0) to AAC while
    /// copying the first video stream.
    /// The input and output are full paths, so neither can be read as an option.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputPath, string? videoCodec, int audioOrdinal = 0)
    {
        var arguments = new List<string>
        {
            "-nostdin", "-hide_banner", "-loglevel", "error",
            "-progress", "pipe:1", "-nostats",
            "-i", inputPath,
            "-map", "0:v:0", "-map", string.Create(CultureInfo.InvariantCulture, $"0:a:{Math.Max(audioOrdinal, 0)}"),
            "-c:v", "copy",
            "-c:a", "aac", "-b:a", "384k",
            "-sn", "-dn",
            "-map_metadata", "-1",
        };

        if (string.Equals(videoCodec, "hevc", StringComparison.OrdinalIgnoreCase))
        {
            // Browsers only accept HEVC in MP4 when it is tagged hvc1.
            arguments.AddRange(["-tag:v", "hvc1"]);
        }

        arguments.AddRange(["-movflags", "+faststart", "-f", "mp4", "-y", outputPath]);
        return arguments;
    }

    /// <summary>Reads progress, as a percentage from 0 to 99, from one <c>-progress</c> line. Null when the line is not a time.</summary>
    public static int? ParseProgress(string line, double? durationSeconds)
    {
        if (durationSeconds is not > 0)
        {
            return null;
        }

        const string prefix = "out_time_us=";
        if (!line.StartsWith(prefix, StringComparison.Ordinal)
            || !long.TryParse(line.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var micro)
            || micro < 0)
        {
            return null;
        }

        var percent = (int)Math.Floor(micro / 1_000_000.0 / durationSeconds.Value * 100);
        return Math.Clamp(percent, 0, 99);
    }

    /// <summary>
    /// The copies to delete, least recently used first, so that <paramref name="neededBytes"/> fit under the cap.
    /// The copy named by <paramref name="keepKey"/> is never chosen.
    /// </summary>
    public static IReadOnlyList<string> SelectEvictions(IReadOnlyList<CacheEntry> entries, long neededBytes, long maxBytes, string? keepKey)
    {
        var total = entries.Sum(e => e.SizeBytes);
        var evict = new List<string>();

        foreach (var entry in entries.Where(e => e.Key != keepKey).OrderBy(e => e.LastUsedUtc))
        {
            if (total + neededBytes <= maxBytes)
            {
                break;
            }

            evict.Add(entry.Key);
            total -= entry.SizeBytes;
        }

        return evict;
    }
}
