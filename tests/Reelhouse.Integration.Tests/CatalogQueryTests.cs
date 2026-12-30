using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Catalog;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Catalog;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Runs the catalog queries against real SQLite with seeded rows, so translation problems show up in tests.</summary>
public sealed class CatalogQueryTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private ReelhouseDbContext _db = null!;
    private readonly Guid _library = Guid.NewGuid();

    public Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ReelhouseDbContext>().UseSqlite(_connection).Options;
        _db = new ReelhouseDbContext(options);
        _db.Database.EnsureCreated();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Movies_ListOnlyPresentMatchedMovies_InTitleOrder_WithArtworkFlags()
    {
        var beta = AddMatchedMovie("Beta Harbor", 2019, MediaKind.Movie, Now.AddDays(-1), poster: true, backdrop: false);
        var alpha = AddMatchedMovie("Alpha Lights", 2020, MediaKind.Movie, Now.AddDays(-2), poster: true, backdrop: true);
        AddMatchedMovie("Gone Tide", 2001, MediaKind.Movie, Now, poster: false, backdrop: false, present: false);
        AddMatchedMovie("A Show", 2002, MediaKind.TvShow, Now, poster: false, backdrop: false);
        AddFile("Unmatched Stone (2003).mkv");
        await _db.SaveChangesAsync();

        var page = await new CatalogService(new EfCatalogStore(_db)).ListMoviesAsync(1, CancellationToken.None);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(new[] { alpha, beta }, page.Items.Select(i => i.MatchId).ToArray());
        Assert.True(page.Items[0].HasPoster);
        Assert.True(page.Items[0].HasBackdrop);
        Assert.False(page.Items[1].HasBackdrop);
    }

    [Fact]
    public async Task Movies_CanBeFilteredByGenre_AndGenresAreListed()
    {
        var drama = AddMatchedMovie("Drama One", 2019, MediaKind.Movie, Now, poster: false, backdrop: false, genres: new[] { "Drama", "Science Fiction" });
        AddMatchedMovie("Comedy One", 2020, MediaKind.Movie, Now, poster: false, backdrop: false, genres: new[] { "Comedy" });
        AddMatchedMovie("Unknown One", 2021, MediaKind.Movie, Now, poster: false, backdrop: false);
        AddMatchedMovie("Gone Drama", 2001, MediaKind.Movie, Now, poster: false, backdrop: false, present: false, genres: new[] { "Western" });
        await _db.SaveChangesAsync();
        var catalog = new CatalogService(new EfCatalogStore(_db));

        var filtered = await catalog.ListMoviesAsync(1, new BrowseQuery(Genre: "drama"), CancellationToken.None);
        var partial = await catalog.ListMoviesAsync(1, new BrowseQuery(Genre: "Dram"), CancellationToken.None);
        var wildcard = await catalog.ListMoviesAsync(1, new BrowseQuery(Genre: "%"), CancellationToken.None);
        var genres = await catalog.ListMovieGenresAsync(CancellationToken.None);

        Assert.Equal(drama, Assert.Single(filtered.Items).MatchId);
        Assert.Equal(new[] { "Drama", "Science Fiction" }, filtered.Items[0].Genres);
        Assert.Empty(partial.Items);
        Assert.Empty(wildcard.Items);
        Assert.Equal(new[] { "Comedy", "Drama", "Science Fiction" }, genres.ToArray());
    }

    [Fact]
    public async Task AllMovies_CarryRatingCollectionAndLength()
    {
        AddMatchedMovie("Delta Run", 1988, MediaKind.Movie, Now, poster: false, backdrop: false);
        await _db.SaveChangesAsync();
        var match = await _db.MetadataMatches.SingleAsync();
        match.SetRatingAndCollection(7.5, "9", "Delta Collection");
        await _db.SaveChangesAsync();

        var movie = Assert.Single(await new CatalogService(new EfCatalogStore(_db)).ListAllMoviesAsync(CancellationToken.None));

        Assert.Equal(7.5, movie.Rating);
        Assert.Equal("9", movie.CollectionId);
        Assert.Equal("Delta Collection", movie.CollectionName);
    }

    [Fact]
    public async Task HiddenMovies_AreLeftOutOfLists_ButTheirPageStillOpens()
    {
        var shown = AddMatchedMovie("Shown Film", 2019, MediaKind.Movie, Now, poster: false, backdrop: false, genres: new[] { "Drama" });
        var hidden = AddMatchedMovie("Hidden Film", 2020, MediaKind.Movie, Now, poster: false, backdrop: false, genres: new[] { "Comedy" }, hidden: true);
        await _db.SaveChangesAsync();
        var catalog = new CatalogService(new EfCatalogStore(_db));

        var page = await catalog.ListMoviesAsync(1, CancellationToken.None);
        var dashboard = await catalog.GetDashboardAsync(includeUnmatched: false, CancellationToken.None);

        Assert.Equal(shown, Assert.Single(page.Items).MatchId);
        Assert.Equal(shown, Assert.Single(dashboard.RecentlyAdded).MatchId);
        Assert.Equal(new[] { "Drama" }, (await catalog.ListMovieGenresAsync(CancellationToken.None)).ToArray());
        Assert.Equal(new[] { 2019 }, (await catalog.ListMovieYearsAsync(CancellationToken.None)).ToArray());
        Assert.NotNull(await catalog.FindMovieAsync(hidden, CancellationToken.None));
    }

    [Fact]
    public async Task Dashboard_RecentlyAdded_NewestFirst_AndUnmatchedCount()
    {
        var older = AddMatchedMovie("Older Film", 2010, MediaKind.Movie, Now.AddDays(-5), poster: false, backdrop: false);
        var newer = AddMatchedMovie("Newer Film", 2011, MediaKind.Movie, Now.AddDays(-1), poster: true, backdrop: false);
        AddFile("No Match Here.mkv");
        await _db.SaveChangesAsync();

        var dashboard = await new CatalogService(new EfCatalogStore(_db)).GetDashboardAsync(includeUnmatched: true, CancellationToken.None);

        Assert.Equal(new[] { newer, older }, dashboard.RecentlyAdded.Select(t => t.MatchId).ToArray());
        Assert.Equal(1, dashboard.UnmatchedFiles);
    }

    [Fact]
    public async Task FindMovie_ReturnsTheTitle_OrNull()
    {
        var id = AddMatchedMovie("Quiet Stone", 2015, MediaKind.Movie, Now, poster: false, backdrop: false, overview: "A short story.");
        await _db.SaveChangesAsync();
        var store = new EfCatalogStore(_db);

        var found = await store.FindMovieAsync(id, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal("Quiet Stone", found!.Title);
        Assert.Equal("A short story.", found.Overview);
        Assert.Equal(_library, found.LibraryId);
        Assert.Null(await store.FindMovieAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Movies_Search_IsCaseInsensitive_AndTreatsWildcardsAsText()
    {
        var harbor = AddMatchedMovie("Harbor Nights", 2019, MediaKind.Movie, Now, poster: false, backdrop: false);
        AddMatchedMovie("Copper Field", 2020, MediaKind.Movie, Now, poster: false, backdrop: false);
        AddMatchedMovie("100% Pure_Gold", 2021, MediaKind.Movie, Now, poster: false, backdrop: false);
        await _db.SaveChangesAsync();
        var service = new CatalogService(new EfCatalogStore(_db));

        var byWord = await service.ListMoviesAsync(1, new BrowseQuery("HARBOR"), CancellationToken.None);
        var percent = await service.ListMoviesAsync(1, new BrowseQuery("%"), CancellationToken.None);
        var underscore = await service.ListMoviesAsync(1, new BrowseQuery("Har_or"), CancellationToken.None);
        var literal = await service.ListMoviesAsync(1, new BrowseQuery("100% Pure_"), CancellationToken.None);
        var quote = await service.ListMoviesAsync(1, new BrowseQuery("'; DROP TABLE MetadataMatches;--"), CancellationToken.None);

        Assert.Equal(harbor, Assert.Single(byWord.Items).MatchId);
        Assert.Equal("100% Pure_Gold", Assert.Single(percent.Items).Title);
        Assert.Equal(0, underscore.TotalCount);
        Assert.Equal("100% Pure_Gold", Assert.Single(literal.Items).Title);
        Assert.Equal(0, quote.TotalCount);
        Assert.Equal(3, (await service.ListMoviesAsync(1, CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task Movies_YearFilter_AndSortOrders()
    {
        var a = AddMatchedMovie("Alpha Lights", 2019, MediaKind.Movie, Now.AddDays(-3), poster: false, backdrop: false);
        var b = AddMatchedMovie("Beta Harbor", 2022, MediaKind.Movie, Now.AddDays(-1), poster: false, backdrop: false);
        var c = AddMatchedMovie("Gamma Tide", 2019, MediaKind.Movie, Now.AddDays(-2), poster: false, backdrop: false);
        AddMatchedMovie("Gone Tide", 2030, MediaKind.Movie, Now, poster: false, backdrop: false, present: false);
        await _db.SaveChangesAsync();
        var service = new CatalogService(new EfCatalogStore(_db));

        var recent = await service.ListMoviesAsync(1, new BrowseQuery(Sort: BrowseSort.Recent), CancellationToken.None);
        var title = await service.ListMoviesAsync(1, new BrowseQuery(Sort: BrowseSort.Title), CancellationToken.None);
        var year = await service.ListMoviesAsync(1, new BrowseQuery(Sort: BrowseSort.Year), CancellationToken.None);
        var only2019 = await service.ListMoviesAsync(1, new BrowseQuery(Year: 2019), CancellationToken.None);
        var years = await service.ListMovieYearsAsync(CancellationToken.None);

        Assert.Equal(new[] { b, c, a }, recent.Items.Select(i => i.MatchId).ToArray());
        Assert.Equal(new[] { a, b, c }, title.Items.Select(i => i.MatchId).ToArray());
        Assert.Equal(new[] { b, a, c }, year.Items.Select(i => i.MatchId).ToArray());
        Assert.Equal(new[] { a, c }, only2019.Items.Select(i => i.MatchId).ToArray());
        Assert.Equal(2, only2019.TotalCount);
        Assert.Equal(new[] { 2022, 2019 }, years.ToArray());
    }

    /// <summary>Adds a file and its confirmed match. Returns the match id.</summary>
    private Guid AddMatchedMovie(string title, int year, MediaKind kind, DateTime confirmed, bool poster, bool backdrop, bool present = true, string? overview = null, string[]? genres = null, bool hidden = false)
    {
        var file = AddFile($"{title} ({year}).mkv", present);
        var matchId = Guid.NewGuid();
        var created = MetadataMatch.Create(matchId, file.Id, "tmdb", "100", kind, title, year, confirmed, overview);
        created.SetGenres(genres);
        created.SetHidden(hidden);
        _db.MetadataMatches.Add(created);
        if (poster)
        {
            _db.ArtworkRecords.Add(ArtworkRecord.Create(Guid.NewGuid(), matchId, ArtworkKind.Poster, Guid.NewGuid().ToString("N") + ".jpg", new string('a', 64), Now));
        }

        if (backdrop)
        {
            _db.ArtworkRecords.Add(ArtworkRecord.Create(Guid.NewGuid(), matchId, ArtworkKind.Backdrop, Guid.NewGuid().ToString("N") + ".jpg", new string('b', 64), Now));
        }

        return matchId;
    }

    private MediaFile AddFile(string fileName, bool present = true)
    {
        var file = MediaFile.Discover(Guid.NewGuid(), _library, Path.Combine(Path.GetTempPath(), "reelhouse-catalog", fileName), 100, Now, Now);
        if (!present)
        {
            file.MarkMissing();
        }

        _db.MediaFiles.Add(file);
        return file;
    }
}
