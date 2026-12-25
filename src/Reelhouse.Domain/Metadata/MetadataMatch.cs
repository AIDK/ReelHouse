namespace Reelhouse.Domain.Metadata;

public enum MediaKind
{
    Movie = 1,
    TvShow = 2,
}

/// <summary>
/// A title the user confirmed from a provider's search results, for one media file.
/// Stored apart from scan records, so a rescan never replaces it.
/// </summary>
public sealed class MetadataMatch
{
    public const int MaxTitleLength = 300;
    public const int MaxProviderLength = 32;
    public const int MaxProviderIdLength = 64;
    public const int MaxOverviewLength = 1000;

    private MetadataMatch()
    {
    }

    private MetadataMatch(
        Guid id,
        Guid mediaFileId,
        string provider,
        string providerId,
        MediaKind kind,
        string title,
        int? year,
        string? overview,
        DateTime nowUtc)
    {
        Id = id;
        MediaFileId = mediaFileId;
        Provider = provider;
        ProviderId = providerId;
        Kind = kind;
        Title = title;
        Year = year;
        Overview = overview;
        ConfirmedUtc = nowUtc;
        RefreshedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid MediaFileId { get; private set; }

    public string Provider { get; private set; } = string.Empty;

    public string ProviderId { get; private set; } = string.Empty;

    public MediaKind Kind { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public int? Year { get; private set; }

    /// <summary>A short description from the provider, shown on the details page. Null when there is none.</summary>
    public string? Overview { get; private set; }

    /// <summary>Genre names in the stored form "|Drama|Comedy|"; see <see cref="GenreList"/>. Null when unknown.</summary>
    public string? Genres { get; private set; }

    /// <summary>Sets the genres. Null (genres not known) leaves the current ones alone; an empty list records "none".</summary>
    public void SetGenres(IEnumerable<string>? names)
    {
        if (names is not null)
        {
            Genres = GenreList.ToStored(names) ?? GenreList.NoneStored;
        }
    }

    /// <summary>True when an administrator hid this title from the Movies, Shows and Home lists. Its page still opens by link.</summary>
    public bool Hidden { get; private set; }

    public void SetHidden(bool hidden) => Hidden = hidden;

    public DateTime ConfirmedUtc { get; private set; }

    public DateTime RefreshedUtc { get; private set; }

    public static MetadataMatch Create(
        Guid id,
        Guid mediaFileId,
        string provider,
        string providerId,
        MediaKind kind,
        string title,
        int? year,
        DateTime nowUtc,
        string? overview = null)
    {
        if (id == Guid.Empty || mediaFileId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        ValidateText(provider, MaxProviderLength, nameof(provider));
        ValidateText(providerId, MaxProviderIdLength, nameof(providerId));
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        return new MetadataMatch(id, mediaFileId, provider.Trim(), providerId.Trim(), kind, title.Trim(), year, ShowMatch.CleanOverview(overview), nowUtc);
    }

    /// <summary>Points the match at a different provider title. Used when the user confirms a new candidate.</summary>
    public void Confirm(string providerId, MediaKind kind, string title, int? year, DateTime nowUtc, string? overview = null)
    {
        ValidateText(providerId, MaxProviderIdLength, nameof(providerId));
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        ProviderId = providerId.Trim();
        Kind = kind;
        Title = title.Trim();
        Year = year;
        Overview = ShowMatch.CleanOverview(overview);
        ConfirmedUtc = nowUtc;
        RefreshedUtc = nowUtc;
    }

    /// <summary>Replaces the title and year with the provider's latest values.</summary>
    public void Refresh(string title, int? year, DateTime nowUtc, string? overview = null)
    {
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        Title = title.Trim();
        Year = year;
        Overview = ShowMatch.CleanOverview(overview);
        RefreshedUtc = nowUtc;
    }

    private static void ValidateText(string value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength)
        {
            throw new ArgumentException($"{name} is required and cannot exceed {maxLength} characters.", name);
        }
    }

    private static void ValidateYear(int? year)
    {
        if (year is not null && (year < 1888 || year > 2100))
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }
    }

    private static void ValidateUtc(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be UTC.", nameof(nowUtc));
        }
    }
}
