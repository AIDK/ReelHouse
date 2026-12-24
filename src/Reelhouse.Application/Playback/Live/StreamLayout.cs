using System.Text.Json;
using Reelhouse.Application.Playback.Conversion;

namespace Reelhouse.Application.Playback.Live;

/// <summary>What live streaming needs from a file: the picture width and the audio tracks.</summary>
public sealed record StreamLayout(int? VideoWidth, IReadOnlyList<AudioTrack> AudioTracks);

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
            }
        }

        return new StreamLayout(width, audio);
    }
}
