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

    /// <summary>Adds a file and its confirmed match. Returns the match id.</summary>
    private Guid AddMatchedMovie(string title, int year, MediaKind kind, DateTime confirmed, bool poster, bool backdrop, bool present = true, string? overview = null)
    {
        var file = AddFile($"{title} ({year}).mkv", present);
        var matchId = Guid.NewGuid();
        _db.MetadataMatches.Add(MetadataMatch.Create(matchId, file.Id, "tmdb", "100", kind, title, year, confirmed, overview));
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
