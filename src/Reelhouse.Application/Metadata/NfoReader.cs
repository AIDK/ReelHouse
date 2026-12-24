using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Reelhouse.Application.Metadata;

/// <summary>Values read from a local NFO file. Any field may be null.</summary>
public sealed record LocalMetadata(string? Title, string? ShowTitle, int? Year, int? Season, int? Episode);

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
                    return new LocalMetadata(Text(root, "title"), null, Number(root, "year"), null, null);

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

    private static string? Text(XElement root, string name)
    {
        var value = root.Element(name)?.Value.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= MaxTextLength ? value : value[..MaxTextLength];
    }

    private static int? Number(XElement root, string name)
    {
        var text = root.Element(name)?.Value.Trim();
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
