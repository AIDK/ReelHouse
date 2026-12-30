namespace Reelhouse.Application.Catalog;

/// <summary>A matched movie as the browse pages show it. No file paths.</summary>
public sealed record CatalogTitle(
    Guid MatchId,
    Guid LibraryId,
    string Title,
    int? Year,
    bool HasPoster,
    bool HasBackdrop,
    DateTime ConfirmedUtc,
    string? Overview = null,
    Guid MediaFileId = default,
    IReadOnlyList<string>? Genres = null,
    double? DurationSeconds = null,
    double? Rating = null,
    string? CollectionId = null,
    string? CollectionName = null);

public sealed record CatalogPage(IReadOnlyList<CatalogTitle> Items, int Page, int PageSize, int TotalCount)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

public sealed record Dashboard(IReadOnlyList<CatalogTitle> RecentlyAdded, int UnmatchedFiles);

/// <summary>Read-only queries for the browse pages. Implemented in Infrastructure.</summary>
public interface ICatalogStore
{
    Task<(IReadOnlyList<CatalogTitle> Items, int Total)> ListMoviesAsync(int skip, int take, BrowseQuery query, CancellationToken cancellationToken);

    /// <summary>The release years that have at least one listed movie, newest first.</summary>
    Task<IReadOnlyList<int>> ListMovieYearsAsync(CancellationToken cancellationToken);

    /// <summary>The genre names that have at least one listed movie, in alphabetical order.</summary>
    Task<IReadOnlyList<string>> ListMovieGenresAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

    Task<IReadOnlyList<CatalogTitle>> RecentMoviesAsync(int take, CancellationToken cancellationToken);

    Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken);

    Task<int> CountUnmatchedFilesAsync(CancellationToken cancellationToken);
}

/// <summary>Browse queries. Pages are server-side, so no full-library list is ever sent.</summary>
public sealed class CatalogService(ICatalogStore store)
{
    public const int PageSize = 48;
    public const int RecentCount = 20;
    public const int MaxPage = 100_000;

    public Task<CatalogPage> ListMoviesAsync(int page, CancellationToken cancellationToken) =>
        ListMoviesAsync(page, new BrowseQuery(), cancellationToken);

    public async Task<CatalogPage> ListMoviesAsync(int page, BrowseQuery query, CancellationToken cancellationToken)
    {
        var current = Math.Clamp(page, 1, MaxPage);
        var (items, total) = await store.ListMoviesAsync((current - 1) * PageSize, PageSize, query, cancellationToken);
        return new CatalogPage(items, current, PageSize, total);
    }

    /// <summary>
    /// Every listed movie, newest addition first. The Movies page builds its shelves from this and filters it in
    /// memory as the visitor types; only what is on screen is sent to the browser.
    /// </summary>
    public async Task<IReadOnlyList<CatalogTitle>> ListAllMoviesAsync(CancellationToken cancellationToken) =>
        (await store.ListMoviesAsync(0, int.MaxValue, new BrowseQuery(Sort: BrowseSort.Recent), cancellationToken)).Items;

    public Task<IReadOnlyList<int>> ListMovieYearsAsync(CancellationToken cancellationToken) =>
        store.ListMovieYearsAsync(cancellationToken);

    public Task<IReadOnlyList<string>> ListMovieGenresAsync(CancellationToken cancellationToken) =>
        store.ListMovieGenresAsync(cancellationToken);

    /// <summary>The dashboard. The unmatched count is included only when the caller is allowed to see it.</summary>
    public async Task<Dashboard> GetDashboardAsync(bool includeUnmatched, CancellationToken cancellationToken)
    {
        var recent = await store.RecentMoviesAsync(RecentCount, cancellationToken);
        var unmatched = includeUnmatched ? await store.CountUnmatchedFilesAsync(cancellationToken) : 0;
        return new Dashboard(recent, unmatched);
    }

    public Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken) =>
        store.FindMovieAsync(matchId, cancellationToken);
}
