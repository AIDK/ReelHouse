namespace Reelhouse.Domain.Metadata;

/// <summary>
/// A manual correction for one media file. Stored apart from scan records, so a rescan never replaces it.
/// Every field is optional; a correction needs at least one value.
/// </summary>
public sealed class MetadataOverride
{
    public const int MaxTitleLength = 300;

    private MetadataOverride()
    {
    }

    private MetadataOverride(Guid id, Guid mediaFileId, DateTime nowUtc)
    {
        Id = id;
        MediaFileId = mediaFileId;
        UpdatedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    public string? Title { get; private set; }

    public int? Year { get; private set; }

    public int? Season { get; private set; }

    public int? Episode { get; private set; }

    public DateTime UpdatedUtc { get; private set; }

    public static MetadataOverride Create(
        Guid id,
        Guid mediaFileId,
        string? title,
        int? year,
        int? season,
        int? episode,
        DateTime nowUtc)
    {
        if (id == Guid.Empty || mediaFileId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        var created = new MetadataOverride(id, mediaFileId, nowUtc);
        created.Update(title, year, season, episode, nowUtc);
        return created;
    }

    public void Update(string? title, int? year, int? season, int? episode, DateTime nowUtc)
    {
        Validate(title, year, season, episode, nowUtc);

        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        Year = year;
        Season = season;
        Episode = episode;
        UpdatedUtc = nowUtc;
    }

    private static void Validate(string? title, int? year, int? season, int? episode, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be UTC.", nameof(nowUtc));
        }

        if (title is not null && title.Trim().Length > MaxTitleLength)
        {
            throw new ArgumentException($"A title cannot exceed {MaxTitleLength} characters.", nameof(title));
        }

        if (year is not null && (year < 1888 || year > 2100))
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        if (season is not null && (season < 0 || season > 200))
        {
            throw new ArgumentOutOfRangeException(nameof(season));
        }

        if (episode is not null && (episode < 0 || episode > 2000))
        {
            throw new ArgumentOutOfRangeException(nameof(episode));
        }

        if (string.IsNullOrWhiteSpace(title) && year is null && season is null && episode is null)
        {
            throw new ArgumentException("A correction needs at least one value.");
        }
    }
}
