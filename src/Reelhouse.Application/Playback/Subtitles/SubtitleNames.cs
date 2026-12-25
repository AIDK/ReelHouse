using Reelhouse.Application.Playback.Live;

namespace Reelhouse.Application.Playback.Subtitles;

/// <summary>A subtitle file found next to a video, with what its name says about it.</summary>
public sealed record SidecarName(string FileName, string Extension, string? Language, bool Forced, bool Sdh);

/// <summary>Reads subtitle file names and builds readable labels. Pure; no I/O.</summary>
public static class SubtitleNames
{
    public static readonly string[] Extensions = [".srt", ".vtt", ".ass", ".ssa"];

    private static readonly HashSet<string> TextCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "subrip", "srt", "ass", "ssa", "mov_text", "webvtt", "text", "subviewer", "microdvd", "ttml",
    };

    /// <summary>Picture-based subtitles (Blu-ray, DVD) cannot be shown by a browser, so only text codecs are offered.</summary>
    public static bool IsTextCodec(string? codec) => codec is not null && TextCodecs.Contains(codec);

    /// <summary>
    /// Matches "Movie.en.srt" or "Movie.English.forced.srt" to the video "Movie.mkv". The name must start with the
    /// video's own name and continue with a dot, so "Movie 2.srt" does not belong to "Movie.mkv".
    /// </summary>
    public static SidecarName? ParseSidecar(string videoFileName, string candidateFileName)
    {
        var extension = Path.GetExtension(candidateFileName);
        if (!Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var videoStem = Path.GetFileNameWithoutExtension(videoFileName);
        var stem = Path.GetFileNameWithoutExtension(candidateFileName);
        if (videoStem.Length == 0 || !stem.StartsWith(videoStem, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = stem[videoStem.Length..];
        if (rest.Length > 0 && rest[0] != '.')
        {
            return null;
        }

        string? language = null;
        var forced = false;
        var sdh = false;
        foreach (var part in rest.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "forced":
                    forced = true;
                    break;
                case "sdh" or "cc" or "hi":
                    sdh = true;
                    break;
                default:
                    if (language is null && AudioTrackLabels.IsLanguage(part))
                    {
                        language = part;
                    }

                    break;
            }
        }

        return new SidecarName(candidateFileName, extension.ToLowerInvariant(), language, forced, sdh);
    }

    public static string Label(string? language, string? title, bool forced, bool sdh)
    {
        var name = string.IsNullOrWhiteSpace(language) ? "Subtitles" : AudioTrackLabels.LanguageName(language);
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(title) && !string.Equals(title.Trim(), name, StringComparison.OrdinalIgnoreCase))
        {
            details.Add(title.Trim());
        }

        if (forced)
        {
            details.Add("forced");
        }

        if (sdh)
        {
            details.Add("SDH");
        }

        var label = details.Count > 0 ? $"{name} ({string.Join(", ", details)})" : name;
        return label.Length <= 80 ? label : label[..80];
    }
}
