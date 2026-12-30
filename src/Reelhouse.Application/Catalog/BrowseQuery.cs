using System.Text;

namespace Reelhouse.Application.Catalog;

public enum BrowseSort
{
    Title,
    Recent,
    Year,
    Rating,
}

/// <summary>
/// What a visitor asked the Movies or Shows page for: a search phrase, a release year and a sort order.
/// Everything is cleaned up by <see cref="Parse"/>, so the stores never see odd input.
/// </summary>
public sealed record BrowseQuery(string? Search = null, int? Year = null, BrowseSort Sort = BrowseSort.Title, string? Genre = null, int? Decade = null)
{
    public const int MaxSearchLength = 100;
    public const int MinYear = 1800;
    public const int MaxYear = 2200;

    /// <summary>The sort used when the address names none: newest additions first.</summary>
    public const BrowseSort DefaultPageSort = BrowseSort.Recent;

    public bool HasFilters => !string.IsNullOrEmpty(Search) || Year is not null || !string.IsNullOrEmpty(Genre) || Decade is not null;

    /// <summary>Cleans values that came from the address bar.</summary>
    public static BrowseQuery Parse(string? search, int? year, string? sort, string? genre = null, int? decade = null)
    {
        var term = Clean(search);
        var cleanYear = year is >= MinYear and <= MaxYear ? year : null;
        var order = (sort ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "title" => BrowseSort.Title,
            "year" => BrowseSort.Year,
            "rating" => BrowseSort.Rating,
            "recent" => BrowseSort.Recent,
            _ => DefaultPageSort,
        };
        // A decade is named by its first year, so ?decade=1987 means the 1980s.
        var cleanDecade = decade is >= MinYear and <= MaxYear ? decade - (decade % 10) : null;
        return new BrowseQuery(term, cleanYear, order, Reelhouse.Domain.Metadata.GenreList.CleanName(genre), cleanDecade);
    }

    public static string SortValue(BrowseSort sort) => sort switch
    {
        BrowseSort.Title => "title",
        BrowseSort.Year => "year",
        BrowseSort.Rating => "rating",
        _ => "recent",
    };

    /// <summary>The address query for a page of this search. Values that equal the defaults are left out.</summary>
    public string ToQueryString(int page)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(Search))
        {
            parts.Add("q=" + Uri.EscapeDataString(Search));
        }

        if (Year is not null)
        {
            parts.Add("year=" + Year.Value);
        }

        if (!string.IsNullOrEmpty(Genre))
        {
            parts.Add("genre=" + Uri.EscapeDataString(Genre));
        }

        if (Decade is not null)
        {
            parts.Add("decade=" + Decade.Value);
        }

        if (Sort != DefaultPageSort)
        {
            parts.Add("sort=" + SortValue(Sort));
        }

        if (page > 1)
        {
            parts.Add("page=" + page);
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
    }

    /// <summary>Escapes the characters LIKE treats as wildcards, using backslash as the escape character.</summary>
    public static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(text.Length);
        var lastWasSpace = true;
        foreach (var ch in text)
        {
            if (char.IsControl(ch) || char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }

                continue;
            }

            builder.Append(ch);
            lastWasSpace = false;
        }

        var cleaned = builder.ToString().Trim();
        if (cleaned.Length > MaxSearchLength)
        {
            cleaned = cleaned[..MaxSearchLength].TrimEnd();
        }

        return cleaned.Length == 0 ? null : cleaned;
    }
}
