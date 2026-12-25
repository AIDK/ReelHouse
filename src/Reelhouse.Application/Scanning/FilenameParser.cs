using System.Globalization;
using System.Text.RegularExpressions;

namespace Reelhouse.Application.Scanning;

public enum MediaMatchKind
{
    Movie = 1,
    Episode = 2,
    NeedsMatch = 3,
}

public sealed record ParsedMedia(
    MediaMatchKind Kind,
    string Title,
    int? Year,
    int? Season,
    int? Episode,
    int? EpisodeEnd,
    string? EpisodeTitle,
    string Reason);

/// <summary>
/// Tolerant, pure filename and folder rules. Handles spaces, dots and underscores, scene-style names,
/// years with or without brackets, SxxExx and NxNN markers, and Season folders. Anything it cannot read
/// becomes NeedsMatch rather than a guess.
/// </summary>
public static class FilenameParser
{
    private static readonly char[] PathSeparators = ['\\', '/'];

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex EpisodeMarker = new(
        @"(?<![a-z0-9])S(?<s>\d{1,2})[ _.-]?E(?<e>\d{1,3})(?:[ _.-]?-?E(?<e2>\d{1,3}))?(?!\d)",
        Options);

    private static readonly Regex AlternateEpisodeMarker = new(
        @"(?<![a-z0-9])(?<s>\d{1,2})x(?<e>\d{1,3})(?!\d)",
        Options);

    private static readonly Regex LeadingEpisodeNumber = new(
        @"^(?<e>\d{1,3})\s*(?:-|\.|\s)\s*(?<t>\S.*)$",
        Options);

    private static readonly Regex SeasonFolder = new(@"^(?:season|series|s)[ _.-]?(?<n>\d{1,3})$", Options);

    private static readonly Regex SpecialsFolder = new(@"^specials?$", Options);

    private static readonly Regex Quality = new(
        @"\b(?:2160p|1080p|720p|576p|480p|4k|uhd|blu ?ray|bdrip|brrip|webrip|web ?dl|hdtv|dvdrip|dvd|x26[45]|h[ .]?26[45]|hevc|avc|aac|ac3|eac3|dts(?: hd)?|truehd|atmos|remux|proper|repack|extended|unrated|imax|hdr10|hdr|10bit|multi|dual audio)\b",
        Options);

    private static readonly Regex Year = new(@"(?<!\d)(?:19|20)\d{2}(?!\d)", Options);

    private static readonly Regex YearInBrackets = new(@"[\(\[\{]\s*(?:19|20)\d{2}\s*[\)\]\}]", Options);

    private static readonly Regex TrailingYear = new(@"(?<!\d)(?:19|20)\d{2}\s*$", Options);

    private static readonly Regex SeasonTail = new(@"\s+S\d{1,2}(?![a-z0-9]).*$", Options);

    private static readonly Regex BracketGroups = new(@"[\[\(\{][^\]\)\}]*[\]\)\}]", Options);

    private static readonly Regex StrayBrackets = new(@"[\[\]\(\)\{\}]", Options);

    private static readonly Regex SitePrefix = new(@"^\s*www\.\S+\s*-\s*", Options);

    private static readonly Regex DotSeparator = new(@"\.(?=\S)", Options);

    private static readonly Regex Whitespace = new(@"\s+", Options);

    /// <summary>Parses a path relative to the library root. Separators may be \ or /.</summary>
    public static ParsedMedia Parse(string relativePath, bool isTvLibrary)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var segments = relativePath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return NeedsMatch("The path is empty.");
        }

        var fileName = segments[^1];
        var folders = segments[..^1];
        var baseName = System.IO.Path.GetFileNameWithoutExtension(fileName);

        return isTvLibrary
            ? ParseEpisode(baseName, folders)
            : ParseMovie(baseName, folders);
    }

    private static ParsedMedia ParseMovie(string baseName, string[] folders)
    {
        var file = ReadNameParts(baseName);
        var title = file.Title;
        var year = file.Year;

        // A folder with a year ("Movie (2010)") is the curated name for the film, so it wins over the file name.
        if (folders.Length > 0)
        {
            var folder = ReadNameParts(folders[^1]);
            if (folder.Year is not null && folder.Title.Length > 0)
            {
                title = folder.Title;
                year = folder.Year;
            }
            else if (title.Length == 0)
            {
                title = folder.Title;
                year ??= folder.Year;
            }
            else
            {
                year ??= folder.Year;
            }
        }

        if (title.Length == 0)
        {
            return NeedsMatch("No movie title could be read from the name.");
        }

        return new ParsedMedia(
            MediaMatchKind.Movie,
            title,
            year,
            null,
            null,
            null,
            null,
            year is null ? "Title read, no year found." : "Title and year read.");
    }

    private static ParsedMedia ParseEpisode(string baseName, string[] folders)
    {
        int? seasonFromFolder = null;
        for (var i = folders.Length - 1; i >= 0 && seasonFromFolder is null; i--)
        {
            seasonFromFolder = SeasonFromFolder(folders[i]);
        }

        string? showFolder = null;
        for (var i = folders.Length - 1; i >= 0; i--)
        {
            if (SeasonFromFolder(folders[i]) is null)
            {
                showFolder = folders[i];
                break;
            }
        }

        var normalized = Normalize(baseName);
        int? season = null;
        int? episode = null;
        int? episodeEnd = null;
        string showText = string.Empty;
        string episodeText = string.Empty;

        var marker = EpisodeMarker.Match(normalized);
        if (!marker.Success)
        {
            marker = AlternateEpisodeMarker.Match(normalized);
        }

        if (marker.Success)
        {
            season = ParseInt(marker.Groups["s"].Value);
            episode = ParseInt(marker.Groups["e"].Value);
            if (marker.Groups["e2"].Success)
            {
                episodeEnd = ParseInt(marker.Groups["e2"].Value);
            }

            showText = normalized[..marker.Index];
            episodeText = normalized[(marker.Index + marker.Length)..];
        }
        else if (seasonFromFolder is not null)
        {
            var leading = LeadingEpisodeNumber.Match(normalized.Trim());
            if (leading.Success)
            {
                episode = ParseInt(leading.Groups["e"].Value);
                episodeText = leading.Groups["t"].Value;
            }
        }

        if (episode is null)
        {
            return NeedsMatch("No episode marker was found in the name.");
        }

        var resolvedSeason = season ?? seasonFromFolder;
        if (resolvedSeason is null)
        {
            return NeedsMatch("The season could not be read from the name or folder.");
        }

        var showName = CleanShow(showText);
        if (showName.Length == 0 && showFolder is not null)
        {
            showName = CleanShow(showFolder);
        }

        if (showName.Length == 0)
        {
            return NeedsMatch("The show name could not be read.");
        }

        var episodeTitle = Clean(CutAtQuality(episodeText));

        return new ParsedMedia(
            MediaMatchKind.Episode,
            showName,
            null,
            resolvedSeason,
            episode,
            episodeEnd,
            episodeTitle.Length == 0 ? null : episodeTitle,
            "Episode marker read.");
    }

    private static (string Title, int? Year) ReadNameParts(string text)
    {
        var normalized = Normalize(text);
        var year = LastYear(normalized);
        var head = year is null ? normalized : normalized[..year.Index];
        int? parsedYear = year is null ? (int?)null : ParseInt(year.Value);
        return (Clean(CutAtQuality(head)), parsedYear);
    }

    private static string CleanShow(string text)
    {
        var normalized = Normalize(text);
        var withoutYear = TrailingYear.Replace(YearInBrackets.Replace(normalized, " "), " ");
        var withoutSeason = SeasonTail.Replace(CutAtQuality(withoutYear), " ");
        return Clean(withoutSeason);
    }

    private static int? SeasonFromFolder(string folder)
    {
        var name = folder.Trim();
        if (SpecialsFolder.IsMatch(name))
        {
            return 0;
        }

        var match = SeasonFolder.Match(name);
        return match.Success ? ParseInt(match.Groups["n"].Value) : null;
    }

    private static Match? LastYear(string text)
    {
        Match? found = null;
        foreach (Match match in Year.Matches(text))
        {
            // A year at the very start is part of the title (for example "2001 A Space Odyssey").
            if (match.Index > 0)
            {
                found = match;
            }
        }

        return found;
    }

    private static string CutAtQuality(string text)
    {
        var match = Quality.Match(text);
        return match.Success ? text[..match.Index] : text;
    }

    /// <summary>Strips a leading "www.Site - " prefix. Dots followed by a non-space are separators, so "Dr. Strange" keeps its dot.</summary>
    private static string Normalize(string text)
    {
        var withoutSite = SitePrefix.Replace(text, string.Empty);
        var spaced = DotSeparator.Replace(withoutSite, " ");
        return spaced.Replace('_', ' ');
    }

    private static string Clean(string text)
    {
        var withoutGroups = BracketGroups.Replace(text, " ");
        var withoutStray = StrayBrackets.Replace(withoutGroups, " ");
        return Whitespace.Replace(withoutStray, " ").Trim(' ', '-', '.', ',');
    }

    private static int ParseInt(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

    private static ParsedMedia NeedsMatch(string reason) =>
        new(MediaMatchKind.NeedsMatch, string.Empty, null, null, null, null, null, reason);
}
