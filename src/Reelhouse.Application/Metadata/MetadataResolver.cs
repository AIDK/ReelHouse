using Reelhouse.Application.Scanning;

namespace Reelhouse.Application.Metadata;

/// <summary>Values a user entered by hand. Null fields fall back to the other sources.</summary>
public sealed record MetadataCorrection(string? Title, int? Year, int? Season, int? Episode);

public enum MetadataSource
{
    Filename = 1,
    LocalNfo = 2,
    Correction = 3,
}

public sealed record ResolvedMetadata(
    MediaMatchKind Kind,
    string Title,
    int? Year,
    int? Season,
    int? Episode,
    string? EpisodeTitle,
    MetadataSource Source);

/// <summary>Chooses the value for each field. Order: manual correction, then local NFO, then the file name.</summary>
public static class MetadataResolver
{
    public static ResolvedMetadata Resolve(ParsedMedia parsed, LocalMetadata? nfo, MetadataCorrection? correction)
    {
        ArgumentNullException.ThrowIfNull(parsed);

        if (correction is not null && HasAnyValue(correction))
        {
            var kind = correction.Season is not null || correction.Episode is not null
                ? MediaMatchKind.Episode
                : parsed.Kind == MediaMatchKind.NeedsMatch ? MediaMatchKind.Movie : parsed.Kind;

            return new ResolvedMetadata(
                kind,
                correction.Title ?? parsed.Title,
                correction.Year ?? parsed.Year,
                correction.Season ?? parsed.Season,
                correction.Episode ?? parsed.Episode,
                parsed.EpisodeTitle,
                MetadataSource.Correction);
        }

        if (nfo is not null)
        {
            if (nfo.Season is not null && nfo.Episode is not null)
            {
                return new ResolvedMetadata(
                    MediaMatchKind.Episode,
                    nfo.ShowTitle ?? parsed.Title,
                    null,
                    nfo.Season,
                    nfo.Episode,
                    nfo.Title,
                    MetadataSource.LocalNfo);
            }

            if (!string.IsNullOrWhiteSpace(nfo.Title))
            {
                return new ResolvedMetadata(
                    MediaMatchKind.Movie,
                    nfo.Title,
                    nfo.Year ?? parsed.Year,
                    null,
                    null,
                    null,
                    MetadataSource.LocalNfo);
            }
        }

        return new ResolvedMetadata(
            parsed.Kind,
            parsed.Title,
            parsed.Year,
            parsed.Season,
            parsed.Episode,
            parsed.EpisodeTitle,
            MetadataSource.Filename);
    }

    private static bool HasAnyValue(MetadataCorrection correction) =>
        !string.IsNullOrWhiteSpace(correction.Title)
        || correction.Year is not null
        || correction.Season is not null
        || correction.Episode is not null;
}
