using System.Text.Json;

namespace Reelhouse.Application.Playback.Live;

/// <summary>One subtitle stream inside a file, counted among the subtitle streams only (0 is the first one).</summary>
public sealed record EmbeddedSubtitle(int Ordinal, string? Language, string? Title, string? Codec, bool Forced);

/// <summary>What live streaming needs from a file: the picture width and the audio tracks. Subtitle streams are listed too.</summary>
public sealed record StreamLayout(int? VideoWidth, IReadOnlyList<AudioTrack> AudioTracks, IReadOnlyList<EmbeddedSubtitle>? Subtitles = null);

public interface IStreamInspector
{
    /// <summary>The layout, or null when the file could not be read.</summary>
    Task<StreamLayout?> InspectAsync(string binDirectory, string fullPath, CancellationToken cancellationToken);
}

public static class StreamLayoutParser
{
    /// <summary>Reads <c>ffprobe -print_format json -show_streams</c> output. Audio tracks are numbered among audio streams only.</summary>
    public static StreamLayout Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        int? width = null;
        var audio = new List<AudioTrack>();
        var subtitles = new List<EmbeddedSubtitle>();

        if (document.RootElement.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var type = stream.TryGetProperty("codec_type", out var typeElement) ? typeElement.GetString() : null;
                if (type == "video" && width is null
                    && stream.TryGetProperty("width", out var widthElement)
                    && widthElement.ValueKind == JsonValueKind.Number
                    && widthElement.TryGetInt32(out var w))
                {
                    width = w;
                }
                else if (type == "audio")
                {
                    var track = AudioTrackSelector.ParseTracks($"{{\"streams\":[{stream.GetRawText()}]}}")[0];
                    audio.Add(track with { Ordinal = audio.Count });
                }
                else if (type == "subtitle")
                {
                    subtitles.Add(new EmbeddedSubtitle(
                        subtitles.Count,
                        ReadText(stream, "tags", "language"),
                        ReadText(stream, "tags", "title"),
                        ReadText(stream, null, "codec_name"),
                        stream.TryGetProperty("disposition", out var disposition)
                            && disposition.ValueKind == JsonValueKind.Object
                            && disposition.TryGetProperty("forced", out var forced)
                            && forced.ValueKind == JsonValueKind.Number
                            && forced.TryGetInt32(out var forcedValue)
                            && forcedValue == 1));
                }
            }
        }

        return new StreamLayout(width, audio, subtitles);
    }

    private static string? ReadText(JsonElement stream, string? container, string name)
    {
        var holder = stream;
        if (container is not null && !(stream.TryGetProperty(container, out holder) && holder.ValueKind == JsonValueKind.Object))
        {
            return null;
        }

        return holder.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
