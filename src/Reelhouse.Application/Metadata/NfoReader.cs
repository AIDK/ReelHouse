using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Reelhouse.Application.Metadata;

/// <summary>Values read from a local NFO file. Any field may be null.</summary>
public sealed record LocalMetadata(
    string? Title,
    string? ShowTitle,
    int? Year,
    int? Season,
    int? Episode,
    string? TmdbId = null,
    string? Overview = null);

/// <summary>
/// Reads Kodi-style NFO files. Pure: takes the text, does no I/O. DTDs and external entities are
/// refused, and the text length is capped, so a hostile file cannot expand or reach the network.
/// </summary>
public static class NfoReader
{
    public const int MaxCharacters = 1024 * 1024;

    private const int MaxTextLength = 200;

    public static LocalMetadata? Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml) || xml.Length > MaxCharacters)
        {
            return null;
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharacters,
        };

        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            var document = XDocument.Load(reader);
            var root = document.Root;
            if (root is null)
            {
                return null;
            }

            switch (root.Name.LocalName)
            {
                case "movie":
                case "tvshow":
                    return new LocalMetadata(
                        Text(root, "title"),
                        null,
                        Number(root, "year") ?? YearOf(root, "premiered") ?? YearOf(root, "releasedate"),
                        null,
                        null,
                        TmdbId(root),
                        Text(root, "plot", MaxOverviewLength));

                case "episodedetails":
                    return new LocalMetadata(
                        Text(root, "title"),
                        Text(root, "showtitle"),
                        null,
                        Number(root, "season"),
                        Number(root, "episode"));

                default:
                    return null;
            }
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private const int MaxOverviewLength = 1000;

    private static string? Text(XElement root, string name, int maxLength = MaxTextLength)
    {
        var value = root.Element(name)?.Value.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    /// <summary>The year part of a date such as 2019-05-01.</summary>
    private static int? YearOf(XElement root, string name)
    {
        var text = root.Element(name)?.Value.Trim();
        return text is { Length: >= 4 } && int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null;
    }

    /// <summary>A TMDB id from <c>uniqueid type="tmdb"</c> or <c>tmdbid</c>. Only whole numbers are accepted.</summary>
    private static string? TmdbId(XElement root)
    {
        var fromUnique = root.Elements("uniqueid")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("type"), "tmdb", StringComparison.OrdinalIgnoreCase))?.Value;
        var text = (fromUnique ?? root.Element("tmdbid")?.Value)?.Trim();
        return text is { Length: > 0 and <= 12 } && text.All(char.IsAsciiDigit) ? text : null;
    }

    private static int? Number(XElement root, string name)
    {
        var text = root.Element(name)?.Value.Trim();
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
