using Reelhouse.Application.Catalog;
using Xunit;

namespace Reelhouse.Application.Tests.Catalog;

public sealed class CatalogServiceTests
{
    [Fact]
    public async Task ListMovies_AsksTheStoreForOnePageAtATime()
    {
        var store = new FakeCatalog(total: 100);
        var service = new CatalogService(store);

        var page = await service.ListMoviesAsync(2, CancellationToken.None);

        Assert.Equal(CatalogService.PageSize, store.LastSkip);
        Assert.Equal(CatalogService.PageSize, store.LastTake);
        Assert.Equal(2, page.Page);
        Assert.Equal(3, page.PageCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task ListMovies_ClampsPagesBelowOne(int requested)
    {
        var store = new FakeCatalog(total: 10);
        var page = await new CatalogService(store).ListMoviesAsync(requested, CancellationToken.None);

        Assert.Equal(1, page.Page);
        Assert.Equal(0, store.LastSkip);
    }

    [Fact]
    public async Task ListMovies_WithNothingMatched_HasOnePageAndNoItems()
    {
        var page = await new CatalogService(new FakeCatalog(total: 0)).ListMoviesAsync(1, CancellationToken.None);

        Assert.Equal(0, page.TotalCount);
        Assert.Equal(1, page.PageCount);
    }

    [Fact]
    public async Task Dashboard_CountsUnmatchedFilesOnlyWhenAllowed()
    {
        var store = new FakeCatalog(total: 0) { Unmatched = 7 };
        var service = new CatalogService(store);

        Assert.Equal(0, (await service.GetDashboardAsync(includeUnmatched: false, CancellationToken.None)).UnmatchedFiles);
        Assert.Equal(7, (await service.GetDashboardAsync(includeUnmatched: true, CancellationToken.None)).UnmatchedFiles);
    }

    private sealed class FakeCatalog(int total) : ICatalogStore
    {
        public BrowseQuery? LastQuery { get; private set; }

        public int? LastSkip { get; private set; }

        public int? LastTake { get; private set; }

        public int Unmatched { get; init; }

        public Task<(IReadOnlyList<CatalogTitle> Items, int Total)> ListMoviesAsync(int skip, int take, BrowseQuery query, CancellationToken cancellationToken)
        {
            LastQuery = query;
            LastSkip = skip;
            LastTake = take;
            return Task.FromResult<(IReadOnlyList<CatalogTitle> Items, int Total)>((Array.Empty<CatalogTitle>(), total));
        }

        public Task<IReadOnlyList<int>> ListMovieYearsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<int>>(Array.Empty<int>());

        public Task<IReadOnlyList<CatalogTitle>> RecentMoviesAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CatalogTitle>>(Array.Empty<CatalogTitle>());

        public Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken) =>
            Task.FromResult<CatalogTitle?>(null);

        public Task<int> CountUnmatchedFilesAsync(CancellationToken cancellationToken) => Task.FromResult(Unmatched);
    }
}
