namespace Reelhouse.Application.Catalog;

/// <summary>One decade on the By decade shelf.</summary>
public sealed record DecadeGroup(int Decade, int Count, IReadOnlyList<CatalogTitle> Titles);

/// <summary>A film series on the Collections shelf, films in release order.</summary>
public sealed record MovieCollection(string Id, string Name, IReadOnlyList<CatalogTitle> Titles);

/// <summary>Filtering, sorting and grouping for the Movies page, over the list of every movie.</summary>
public static class MovieBrowser
{
    public static int? DecadeOf(int? year) => year is { } y ? y - (y % 10) : null;

    /// <summary>The movies a query asks for. <paramref name="movies"/> arrives newest addition first.</summary>
    public static IReadOnlyList<CatalogTitle> Apply(IReadOnlyList<CatalogTitle> movies, BrowseQuery query)
    {
        ArgumentNullException.ThrowIfNull(movies);
        ArgumentNullException.ThrowIfNull(query);

        var matching = movies.Where(m =>
            (string.IsNullOrEmpty(query.Search) || m.Title.Contains(query.Search, StringComparison.OrdinalIgnoreCase))
            && (query.Year is null || m.Year == query.Year)
            && (query.Decade is null || DecadeOf(m.Year) == query.Decade)
            && (string.IsNullOrEmpty(query.Genre) || (m.Genres?.Contains(query.Genre, StringComparer.OrdinalIgnoreCase) ?? false)));

        return query.Sort switch
        {
            BrowseSort.Title => matching.OrderBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Year).ToList(),
            BrowseSort.Year => matching.OrderByDescending(m => m.Year).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            BrowseSort.Rating => matching.OrderByDescending(m => m.Rating ?? -1).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => matching.ToList(),
        };
    }

    public static IReadOnlyList<string> Genres(IReadOnlyList<CatalogTitle> movies) =>
        movies.SelectMany(m => m.Genres ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Decades that have a movie, oldest first, each with its earliest titles up to <paramref name="perDecade"/>.</summary>
    public static IReadOnlyList<DecadeGroup> Decades(IReadOnlyList<CatalogTitle> movies, int perDecade) =>
        movies.Where(m => m.Year is not null)
            .GroupBy(m => DecadeOf(m.Year)!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new DecadeGroup(
                g.Key,
                g.Count(),
                g.OrderBy(m => m.Year).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase).Take(perDecade).ToList()))
            .ToList();

    /// <summary>
    /// Film series with at least two movies here, each in release order, sorted by name. A series with one film in
    /// the library is not shown.
    /// </summary>
    public static IReadOnlyList<MovieCollection> Collections(IReadOnlyList<CatalogTitle> movies) =>
        movies.Where(m => m.CollectionId is not null && m.CollectionName is not null)
            .GroupBy(m => m.CollectionId!, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => new MovieCollection(
                g.Key,
                ShortCollectionName(g.First().CollectionName!),
                g.OrderBy(m => m.Year).ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Provider names read "Something Collection"; the shelf already says these are collections.
    private static string ShortCollectionName(string name)
    {
        const string Suffix = " Collection";
        return name.Length > Suffix.Length && name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
            ? name[..^Suffix.Length]
            : name;
    }

    /// <summary>A running time such as "1h 47m", or null when the file's length is not known.</summary>
    public static string? Runtime(double? seconds)
    {
        if (seconds is not >= 60)
        {
            return null;
        }

        var minutes = (int)Math.Round(seconds.Value / 60);
        return minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";
    }
}
