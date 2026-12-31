using System.Globalization;
using System.Text;

namespace Reelhouse.Domain.Metadata;

/// <summary>Whether a show is still being made, as the provider reports it.</summary>
public enum ShowStatus
{
    Continuing = 1,
    Ended = 2,
}

/// <summary>
/// A TV show the user confirmed from a provider's search results. One match covers every episode file in a
/// library whose show title has the same key, so a show is matched once instead of once per file.
/// Stored apart from scan records, so a rescan never replaces it.
/// </summary>
public sealed class ShowMatch
{
    public const int MaxTitleLength = 300;
    public const int MaxKeyLength = 300;
    public const int MaxProviderLength = 32;
    public const int MaxProviderIdLength = 64;
    public const int MaxOverviewLength = 1000;

    private ShowMatch()
    {
    }

    private ShowMatch(
        Guid id,
        Guid libraryId,
        string showKey,
        string provider,
        string providerId,
        string title,
        int? year,
        string? overview,
        DateTime nowUtc)
    {
        Id = id;
        LibraryId = libraryId;
        ShowKey = showKey;
        Provider = provider;
        ProviderId = providerId;
        Title = title;
        Year = year;
        Overview = overview;
        ConfirmedUtc = nowUtc;
        RefreshedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    /// <summary>The normalised show title that episode files are grouped by. See <see cref="NormalizeKey"/>.</summary>
    public string ShowKey { get; private set; } = string.Empty;

    public string Provider { get; private set; } = string.Empty;

    public string ProviderId { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public int? Year { get; private set; }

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

    /// <summary>The provider's average score out of ten; 0 when nobody has voted. Null until details were fetched.</summary>
    public double? VoteAverage { get; private set; }

    public ShowStatus? Status { get; private set; }

    /// <summary>
    /// Records the rating and status from a details reply. A null rating means the reply did not carry them,
    /// so what is stored is left alone.
    /// </summary>
    public void SetRatingAndStatus(double? rating, ShowStatus? status)
    {
        if (rating is not { } value || !double.IsFinite(value))
        {
            return;
        }

        VoteAverage = Math.Clamp(value, 0, 10);
        Status = status ?? Status;
    }

    /// <summary>True when an administrator hid this title from the Movies, Shows and Home lists. Its page still opens by link.</summary>
    public bool Hidden { get; private set; }

    public void SetHidden(bool hidden) => Hidden = hidden;

    public DateTime ConfirmedUtc { get; private set; }

    public DateTime RefreshedUtc { get; private set; }

    /// <summary>
    /// Lower-cases a show title and reduces it to letters and digits separated by single spaces, so
    /// "The.Example_Show" and "the example show" share a key. Returns an empty string when nothing is left.
    /// </summary>
    public static string NormalizeKey(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(title.Length);
        var pendingSpace = false;
        foreach (var ch in title.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                pendingSpace = false;
                builder.Append(char.ToLower(ch, CultureInfo.InvariantCulture));
            }
            else
            {
                pendingSpace = true;
            }
        }

        var key = builder.ToString();
        return key.Length <= MaxKeyLength ? key : key[..MaxKeyLength].TrimEnd();
    }

    public static ShowMatch Create(
        Guid id,
        Guid libraryId,
        string showKey,
        string provider,
        string providerId,
        string title,
        int? year,
        string? overview,
        DateTime nowUtc)
    {
        if (id == Guid.Empty || libraryId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        ValidateText(showKey, MaxKeyLength, nameof(showKey));
        ValidateText(provider, MaxProviderLength, nameof(provider));
        ValidateText(providerId, MaxProviderIdLength, nameof(providerId));
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        return new ShowMatch(id, libraryId, showKey.Trim(), provider.Trim(), providerId.Trim(), title.Trim(), year, CleanOverview(overview), nowUtc);
    }

    /// <summary>Points the match at a different provider show. Used when the user confirms a new candidate.</summary>
    public void Confirm(string providerId, string title, int? year, string? overview, DateTime nowUtc)
    {
        ValidateText(providerId, MaxProviderIdLength, nameof(providerId));
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        // A different show has its own rating and status.
        if (!string.Equals(ProviderId, providerId.Trim(), StringComparison.Ordinal))
        {
            VoteAverage = null;
            Status = null;
        }

        ProviderId = providerId.Trim();
        Title = title.Trim();
        Year = year;
        Overview = CleanOverview(overview);
        ConfirmedUtc = nowUtc;
        RefreshedUtc = nowUtc;
    }

    /// <summary>Replaces the title, year and overview with the provider's latest values.</summary>
    public void Refresh(string title, int? year, string? overview, DateTime nowUtc)
    {
        ValidateText(title, MaxTitleLength, nameof(title));
        ValidateYear(year);
        ValidateUtc(nowUtc);

        Title = title.Trim();
        Year = year;
        Overview = CleanOverview(overview);
        RefreshedUtc = nowUtc;
    }

    internal static string? CleanOverview(string? overview)
    {
        if (string.IsNullOrWhiteSpace(overview))
        {
            return null;
        }

        var text = overview.Trim();
        return text.Length <= MaxOverviewLength ? text : text[..MaxOverviewLength].TrimEnd();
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
