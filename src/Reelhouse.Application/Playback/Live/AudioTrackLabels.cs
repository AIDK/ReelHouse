using System.Globalization;

namespace Reelhouse.Application.Playback.Live;

/// <summary>One entry of the audio menu on the watch page.</summary>
public sealed record AudioTrackOption(int Ordinal, string Label);

/// <summary>The audio menu for a file: its tracks, the one chosen by default, and the one a browser plays on its own.</summary>
public sealed record AudioTrackMenu(IReadOnlyList<AudioTrackOption> Options, int DefaultOrdinal, int BrowserDefaultOrdinal);

/// <summary>Builds readable names for audio tracks. Pure; no I/O.</summary>
public static class AudioTrackLabels
{
    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eng"] = "English", ["en"] = "English", ["ita"] = "Italian", ["it"] = "Italian",
        ["fre"] = "French", ["fra"] = "French", ["fr"] = "French", ["ger"] = "German", ["deu"] = "German", ["de"] = "German",
        ["spa"] = "Spanish", ["es"] = "Spanish", ["por"] = "Portuguese", ["pt"] = "Portuguese",
        ["dut"] = "Dutch", ["nld"] = "Dutch", ["nl"] = "Dutch", ["swe"] = "Swedish", ["sv"] = "Swedish",
        ["nor"] = "Norwegian", ["no"] = "Norwegian", ["dan"] = "Danish", ["da"] = "Danish", ["fin"] = "Finnish", ["fi"] = "Finnish",
        ["rus"] = "Russian", ["ru"] = "Russian", ["pol"] = "Polish", ["pl"] = "Polish", ["cze"] = "Czech", ["ces"] = "Czech",
        ["hun"] = "Hungarian", ["tur"] = "Turkish", ["gre"] = "Greek", ["ell"] = "Greek", ["heb"] = "Hebrew", ["ara"] = "Arabic",
        ["hin"] = "Hindi", ["jpn"] = "Japanese", ["ja"] = "Japanese", ["kor"] = "Korean", ["ko"] = "Korean",
        ["chi"] = "Chinese", ["zho"] = "Chinese", ["zh"] = "Chinese", ["tha"] = "Thai", ["vie"] = "Vietnamese",
        ["lat"] = "Latin", ["und"] = "Unknown language",
    };

    private static readonly Dictionary<string, string> Codecs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aac"] = "AAC", ["ac3"] = "Dolby Digital", ["eac3"] = "Dolby Digital Plus", ["dts"] = "DTS", ["truehd"] = "Dolby TrueHD",
        ["mp3"] = "MP3", ["opus"] = "Opus", ["flac"] = "FLAC", ["vorbis"] = "Vorbis", ["pcm_s16le"] = "PCM", ["pcm_s24le"] = "PCM",
    };

    /// <summary>True for a language code or a full language name that this app knows, such as "eng" or "English".</summary>
    public static bool IsLanguage(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && text.Trim() is var trimmed
        && !string.Equals(trimmed, "und", StringComparison.OrdinalIgnoreCase)
        && (Languages.ContainsKey(trimmed) || Languages.Values.Contains(trimmed, StringComparer.OrdinalIgnoreCase));

    public static string LanguageName(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "Unknown language";
        }

        var trimmed = code.Trim();
        return Languages.TryGetValue(trimmed, out var name) ? name : trimmed;
    }

    public static string ChannelsName(int? channels) => channels switch
    {
        null or <= 0 => string.Empty,
        1 => "mono",
        2 => "stereo",
        6 => "5.1",
        8 => "7.1",
        var other => string.Create(CultureInfo.InvariantCulture, $"{other} channels"),
    };

    /// <summary>For example "English - Dolby Digital Plus 5.1", or "Italian - Commentary (stereo)" when the file names the track.</summary>
    public static string Build(AudioTrack track)
    {
        var language = LanguageName(track.Language);
        var channels = ChannelsName(track.Channels);
        var title = string.IsNullOrWhiteSpace(track.Title) ? null : track.Title.Trim();
        var codec = track.Codec is not null && Codecs.TryGetValue(track.Codec, out var name) ? name : track.Codec?.ToUpperInvariant();

        string detail;
        if (title is not null)
        {
            detail = channels.Length > 0 ? $"{title} ({channels})" : title;
        }
        else
        {
            detail = string.Join(' ', new[] { codec, channels }.Where(part => !string.IsNullOrEmpty(part)));
        }

        var label = detail.Length > 0 ? $"{language} - {detail}" : language;
        return label.Length <= 120 ? label : label[..120];
    }

    /// <summary>The menu for a file, or null when it has fewer than two tracks (nothing to choose).</summary>
    public static AudioTrackMenu? BuildMenu(IReadOnlyList<AudioTrack> tracks)
    {
        if (tracks.Count < 2)
        {
            return null;
        }

        var options = tracks.Select(t => new AudioTrackOption(t.Ordinal, Build(t))).ToList();
        var browserDefault = tracks.FirstOrDefault(t => t.IsDefault)?.Ordinal ?? tracks[0].Ordinal;
        return new AudioTrackMenu(options, AudioTrackSelector.Choose(tracks), browserDefault);
    }
}
