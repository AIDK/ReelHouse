using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Catalog;

/// <summary>A matched TV show as the browse pages show it. No file paths.</summary>
public sealed record ShowTitle(
    Guid MatchId,
    Guid LibraryId,
    string Title,
    int? Year,
    string? Overview,
    bool HasPoster,
    bool HasBackdrop,
    int EpisodeCount,
    int SeasonCount,
    DateTime ConfirmedUtc,
    IReadOnlyList<string>? Genres = null);

public sealed record ShowPage(IReadOnlyList<ShowTitle> Items, int Page, int PageSize, int TotalCount)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

/// <summary>One season of a show. Number is null for episode files whose season could not be read.</summary>
public sealed record SeasonInfo(int? Number, IReadOnlyList<EpisodeEntry> Episodes);

public sealed record ShowDetails(ShowTitle Show, IReadOnlyList<SeasonInfo> Seasons);

/// <summary>
/// Browse queries for TV shows. Only matched shows with at least one episode file that is still present are
/// listed, as with movies. The show list is built from the library files, so paging happens in memory.
/// </summary>
public sealed class ShowCatalogService(ILibraryRepository libraries, ShowService shows, IEpisodeInfoStore? episodeInfo = null)
{
    public const int PageSize = 48;
    public const int RecentCount = 20;
    public const int MaxPage = 100_000;

    public Task<ShowPage> ListShowsAsync(int page, CancellationToken cancellationToken) =>
        ListShowsAsync(page, new BrowseQuery(), cancellationToken);

    public async Task<ShowPage> ListShowsAsync(int page, BrowseQuery query, CancellationToken cancellationToken)
    {
        IEnumerable<ShowTitle> found = (await LoadMatchedAsync(cancellationToken)).Select(x => ToTitle(x.Group));

        if (!string.IsNullOrEmpty(query.Search))
        {
            found = found.Where(s => s.Title.Contains(query.Search, StringComparison.OrdinalIgnoreCase));
        }

        if (query.Year is { } year)
        {
            found = found.Where(s => s.Year == year);
        }

        if (!string.IsNullOrEmpty(query.Genre))
        {
            found = found.Where(s => s.Genres is not null && s.Genres.Contains(query.Genre, StringComparer.OrdinalIgnoreCase));
        }

        var all = (query.Sort switch
        {
            BrowseSort.Recent => found.OrderByDescending(s => s.ConfirmedUtc).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            BrowseSort.Year => found.OrderByDescending(s => s.Year ?? int.MinValue).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase),
            _ => found.OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Year),
        }).ToList();

        var current = Math.Clamp(page, 1, MaxPage);
        var items = all.Skip((current - 1) * PageSize).Take(PageSize).ToList();
        return new ShowPage(items, current, PageSize, all.Count);
    }

    /// <summary>The release years that have at least one listed show, newest first.</summary>
    public async Task<IReadOnlyList<int>> ListYearsAsync(CancellationToken cancellationToken) =>
        (await LoadMatchedAsync(cancellationToken))
            .Select(x => x.Group.Match!.Year)
            .Where(y => y is not null)
            .Select(y => y!.Value)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

    /// <summary>The genre names that have at least one listed show, in alphabetical order.</summary>
    public async Task<IReadOnlyList<string>> ListGenresAsync(CancellationToken cancellationToken) =>
        (await LoadMatchedAsync(cancellationToken))
            .SelectMany(x => GenreList.Split(x.Group.Match!.Genres))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The shows matched most recently, newest first.</summary>
    public async Task<IReadOnlyList<ShowTitle>> RecentShowsAsync(int take, CancellationToken cancellationToken) =>
        (await LoadMatchedAsync(cancellationToken))
            .Select(x => ToTitle(x.Group))
            .OrderByDescending(s => s.ConfirmedUtc)
            .Take(Math.Max(0, take))
            .ToList();

    /// <summary>A show with its episodes grouped by season, or null when there is no such matched show.</summary>
    public async Task<ShowDetails?> FindShowAsync(Guid matchId, CancellationToken cancellationToken)
    {
        foreach (var (library, group) in await LoadMatchedAsync(cancellationToken, includeHidden: true))
        {
            if (group.Match!.Id != matchId)
            {
                continue;
            }

            var episodes = await shows.ListEpisodesAsync(library, group.ShowKey, cancellationToken);
            episodes = await WithDetailsAsync(group.Match!.Id, episodes, cancellationToken);
            var seasons = episodes
                .GroupBy(e => e.Season)
                .OrderBy(g => g.Key ?? int.MaxValue)
                .Select(g => new SeasonInfo(g.Key, g.ToList()))
                .ToList();
            return new ShowDetails(ToTitle(group), seasons);
        }

        return null;
    }

    /// <summary>Adds the provider's episode title, summary and still where they were fetched. Files keep their own numbers.</summary>
    private async Task<IReadOnlyList<EpisodeEntry>> WithDetailsAsync(Guid showMatchId, IReadOnlyList<EpisodeEntry> episodes, CancellationToken cancellationToken)
    {
        if (episodeInfo is null)
        {
            return episodes;
        }

        var details = (await episodeInfo.ListAsync(showMatchId, cancellationToken))
            .GroupBy(d => (d.Season, d.Episode))
            .ToDictionary(g => g.Key, g => g.First());
        return episodes
            .Select(e => e.Season is int season && e.Episode is int number && details.TryGetValue((season, number), out var info)
                ? e with { Title = info.Title, Overview = info.Overview, InfoId = info.Id, HasStill = info.HasStill }
                : e)
            .ToList();
    }

    private async Task<List<(MediaLibrary Library, ShowGroup Group)>> LoadMatchedAsync(CancellationToken cancellationToken, bool includeHidden = false)
    {
        var result = new List<(MediaLibrary, ShowGroup)>();
        foreach (var library in await libraries.ListAsync(cancellationToken))
        {
            if (library.Kind != LibraryKind.TvShows)
            {
                continue;
            }

            foreach (var group in await shows.ListShowsAsync(library, cancellationToken))
            {
                if (group.Match is not null && (includeHidden || !group.Match.Hidden))
                {
                    result.Add((library, group));
                }
            }
        }

        return result;
    }

    private static ShowTitle ToTitle(ShowGroup group)
    {
        var match = group.Match!;
        return new ShowTitle(
            match.Id,
            match.LibraryId,
            match.Title,
            match.Year,
            match.Overview,
            group.HasPoster,
            group.HasBackdrop,
            group.EpisodeCount,
            group.SeasonCount,
            match.ConfirmedUtc,
            GenreList.Split(match.Genres));
    }
}
