using System.Globalization;
using System.Text.Json;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Scanning;

/// <summary>Reads the small JSON document from <c>ffprobe -print_format json</c>. Pure; no I/O.</summary>
public static class ProbeOutputParser
{
    public static ProbeResult Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        string? container = null;
        double? duration = null;
        if (root.TryGetProperty("format", out var format))
        {
            if (format.TryGetProperty("format_name", out var name) && name.ValueKind == JsonValueKind.String)
            {
                container = name.GetString();
            }

            if (format.TryGetProperty("duration", out var durationElement)
                && durationElement.ValueKind == JsonValueKind.String
                && double.TryParse(durationElement.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
            {
                duration = seconds;
            }
        }

        string? videoCodec = null;
        string? audioCodec = null;
        var audio = 0;
        var subtitles = 0;

        if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var type = stream.TryGetProperty("codec_type", out var typeElement) ? typeElement.GetString() : null;
                switch (type)
                {
                    case "video":
                        videoCodec ??= stream.TryGetProperty("codec_name", out var codec) ? codec.GetString() : null;
                        break;
                    case "audio":
                        audio++;
                        // A stream whose codec ffprobe cannot name still counts as probed, or every scan would probe it again.
                        audioCodec ??= stream.TryGetProperty("codec_name", out var audioName) && !string.IsNullOrWhiteSpace(audioName.GetString())
                            ? audioName.GetString()
                            : "unknown";
                        break;
                    case "subtitle":
                        subtitles++;
                        break;
                }
            }
        }

        return new ProbeResult(container, duration, videoCodec, audio, subtitles, audioCodec);
    }
}
