using System.Text;
using System.Text.RegularExpressions;

namespace Reelhouse.Application.Playback.Subtitles;

/// <summary>Turns subtitle file contents into WebVTT, which every browser can show. Pure; no I/O.</summary>
public static partial class SubtitleText
{
    /// <summary>Larger files are refused, so a bad file cannot fill memory.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Decodes as UTF-8 (with or without a byte order mark), falling back to Latin-1 for old files.</summary>
    public static string Decode(byte[] bytes)
    {
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes, offset, bytes.Length - offset);
        }
    }

    /// <summary>SubRip (.srt) to WebVTT: a header, dots instead of commas in times, and no style codes such as {\an8}.</summary>
    public static string SrtToVtt(string srt)
    {
        var text = srt.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var builder = new StringBuilder("WEBVTT\n\n");
        foreach (var line in text.Split('\n'))
        {
            if (line.Contains("-->", StringComparison.Ordinal))
            {
                builder.Append(SrtTime().Replace(line, "$1.$2")).Append('\n');
            }
            else
            {
                builder.Append(StyleCode().Replace(line, string.Empty)).Append('\n');
            }
        }

        return builder.ToString();
    }

    /// <summary>A WebVTT file as it is, with a missing header added. Returns null when it does not look like WebVTT at all.</summary>
    public static string? NormaliseVtt(string vtt)
    {
        var text = vtt.TrimStart('\uFEFF');
        if (text.StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            return text;
        }

        return text.Contains("-->", StringComparison.Ordinal) ? "WEBVTT\n\n" + text : null;
    }

    [GeneratedRegex(@"(\d{1,2}:\d{2}:\d{2}),(\d{3})")]
    private static partial Regex SrtTime();

    [GeneratedRegex(@"\{\\[^}]*\}")]
    private static partial Regex StyleCode();
}
