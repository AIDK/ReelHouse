using System.Text.Json;

namespace Reelhouse.Application.Playback.Conversion;

/// <summary>One audio stream of a file, counted among the audio streams only (0 is the first audio stream).</summary>
public sealed record AudioTrack(int Ordinal, string? Language, bool IsDefault);

/// <summary>Lists the audio streams of a file. Implemented in Infrastructure with ffprobe.</summary>
public interface IAudioTrackLister
{
    /// <summary>The audio streams, or null when the file could not be read.</summary>
    Task<IReadOnlyList<AudioTrack>?> ListAsync(string binDirectory, string fullPath, CancellationToken cancellationToken);
}

/// <summary>Chooses which audio stream to convert. Pure; no I/O.</summary>
public static class AudioTrackSelector
{
    /// <summary>The first English track; otherwise the track flagged default; otherwise the first track.</summary>
    public static int Choose(IReadOnlyList<AudioTrack> tracks)
    {
        var english = tracks.FirstOrDefault(t => IsEnglish(t.Language));
        if (english is not null)
        {
            return english.Ordinal;
        }

        return tracks.FirstOrDefault(t => t.IsDefault)?.Ordinal ?? 0;
    }

    public static bool IsEnglish(string? language) =>
        language is not null
        && language.Trim().ToLowerInvariant() is "eng" or "en" or "english" or "en-us" or "en-gb";

    /// <summary>Reads <c>ffprobe -print_format json -show_streams -select_streams a</c> output.</summary>
    public static IReadOnlyList<AudioTrack> ParseTracks(string json)
    {
        using var document = JsonDocument.Parse(json);
        var tracks = new List<AudioTrack>();
        if (!document.RootElement.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
        {
            return tracks;
        }

        foreach (var stream in streams.EnumerateArray())
        {
            string? language = null;
            if (stream.TryGetProperty("tags", out var tags)
                && tags.ValueKind == JsonValueKind.Object
                && tags.TryGetProperty("language", out var lang)
                && lang.ValueKind == JsonValueKind.String)
            {
                language = lang.GetString();
            }

            var isDefault = stream.TryGetProperty("disposition", out var disposition)
                && disposition.ValueKind == JsonValueKind.Object
                && disposition.TryGetProperty("default", out var flag)
                && flag.ValueKind == JsonValueKind.Number
                && flag.TryGetInt32(out var value)
                && value == 1;

            tracks.Add(new AudioTrack(tracks.Count, language, isDefault));
        }

        return tracks;
    }
}
