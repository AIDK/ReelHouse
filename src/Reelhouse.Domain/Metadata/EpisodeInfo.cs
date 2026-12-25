namespace Reelhouse.Domain.Metadata;

/// <summary>
/// The provider's details for one episode of a matched show: title, summary, air date and a still picture.
/// Kept apart from the scan records, so a rescan never replaces it. The still's file name is generated, never
/// taken from the provider.
/// </summary>
public sealed class EpisodeInfo
{
    public const int MaxTitleLength = 300;
    public const int MaxOverviewLength = 1500;
    public const int MaxAirDateLength = 10;
    public const int MaxProviderIdLength = 64;
    public const int MaxStillPathLength = 80;

    private EpisodeInfo()
    {
        ProviderId = string.Empty;
        Title = string.Empty;
    }

    private EpisodeInfo(Guid id, Guid showMatchId, string providerId, int season, int episode, string title, string? overview, string? airDate, string? stillPath, DateTime nowUtc)
    {
        Id = id;
        ShowMatchId = showMatchId;
        ProviderId = providerId;
        Season = season;
        Episode = episode;
        Title = title;
        Overview = overview;
        AirDate = airDate;
        StillPath = stillPath;
        UpdatedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid ShowMatchId { get; private set; }

    /// <summary>The provider's id of the show these details came from. A different id means the show was matched again.</summary>
    public string ProviderId { get; private set; }

    public int Season { get; private set; }

    public int Episode { get; private set; }

    public string Title { get; private set; }

    public string? Overview { get; private set; }

    /// <summary>Like 2019-04-21, or null.</summary>
    public string? AirDate { get; private set; }

    /// <summary>The provider's path of the still, for example /abc.jpg. Null when the episode has none.</summary>
    public string? StillPath { get; private set; }

    /// <summary>The stored thumbnail, or null when it has not been fetched yet.</summary>
    public string? StillFileName { get; private set; }

    public DateTime UpdatedUtc { get; private set; }

    public bool HasStill => StillFileName is not null;

    public static EpisodeInfo Create(Guid id, Guid showMatchId, string providerId, int season, int episode, string title, string? overview, string? airDate, string? stillPath, DateTime nowUtc)
    {
        if (id == Guid.Empty || showMatchId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        if (string.IsNullOrWhiteSpace(providerId) || providerId.Length > MaxProviderIdLength)
        {
            throw new ArgumentException("A provider id is required.", nameof(providerId));
        }

        if (season < 0 || episode < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(season), "Season and episode numbers cannot be negative.");
        }

        var info = new EpisodeInfo(id, showMatchId, providerId, season, episode, Clean(title, MaxTitleLength) ?? throw new ArgumentException("A title is required.", nameof(title)), null, null, null, nowUtc);
        info.Update(title, overview, airDate, stillPath, nowUtc);
        return info;
    }

    /// <summary>Replaces the details. A changed still path drops the stored thumbnail so it is fetched again.</summary>
    public void Update(string title, string? overview, string? airDate, string? stillPath, DateTime nowUtc)
    {
        Title = Clean(title, MaxTitleLength) ?? throw new ArgumentException("A title is required.", nameof(title));
        Overview = Clean(overview, MaxOverviewLength);
        AirDate = Clean(airDate, MaxAirDateLength);

        var cleanedPath = stillPath is { Length: <= MaxStillPathLength } ? stillPath : null;
        if (cleanedPath != StillPath)
        {
            StillFileName = null;
        }

        StillPath = cleanedPath;
        UpdatedUtc = nowUtc;
    }

    public void SetStill(string fileName)
    {
        if (!ArtworkRecord.IsValidFileName(fileName))
        {
            throw new ArgumentException("Artwork file names are generated and must match the pattern.", nameof(fileName));
        }

        StillFileName = fileName;
    }

    public void ClearStill() => StillFileName = null;

    private static string? Clean(string? text, int maxLength)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
