using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Artwork;
using Reelhouse.Infrastructure.Metadata;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Runs the show match store and the artwork query on real SQLite, so mapping problems show up in tests.</summary>
public sealed class ShowMatchStoreTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private ReelhouseDbContext _db = null!;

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
    public async Task SaveAndFind_RoundTripsAShowMatch_WithItsOverview()
    {
        var library = Guid.NewGuid();
        var store = new EfShowMatchStore(_db);
        await store.SaveAsync(ShowMatch.Create(Guid.NewGuid(), library, "harbor show", "tmdb", "77", "Harbor Show", 2018, "A town by the sea.", Now), CancellationToken.None);

        var found = await store.FindAsync(library, "harbor show", CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal("Harbor Show", found!.Title);
        Assert.Equal("A town by the sea.", found.Overview);
        Assert.Null(await store.FindAsync(Guid.NewGuid(), "harbor show", CancellationToken.None));
    }

    [Fact]
    public async Task TheSameShowKeyTwiceInOneLibrary_IsRefused_ButAnotherLibraryMayHaveIt()
    {
        var library = Guid.NewGuid();
        _db.ShowMatches.Add(ShowMatch.Create(Guid.NewGuid(), library, "harbor show", "tmdb", "1", "One", null, null, Now));
        await _db.SaveChangesAsync();

        _db.ShowMatches.Add(ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "harbor show", "tmdb", "1", "One", null, null, Now));
        await _db.SaveChangesAsync();

        _db.ShowMatches.Add(ShowMatch.Create(Guid.NewGuid(), library, "harbor show", "tmdb", "2", "Two", null, null, Now));
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task ListAndRemove_WorkPerLibrary()
    {
        var library = Guid.NewGuid();
        var store = new EfShowMatchStore(_db);
        var first = ShowMatch.Create(Guid.NewGuid(), library, "a show", "tmdb", "1", "A Show", null, null, Now);
        await store.SaveAsync(first, CancellationToken.None);
        await store.SaveAsync(ShowMatch.Create(Guid.NewGuid(), library, "b show", "tmdb", "2", "B Show", null, null, Now), CancellationToken.None);
        await store.SaveAsync(ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "c show", "tmdb", "3", "C Show", null, null, Now), CancellationToken.None);

        Assert.Equal(2, (await store.ListAsync(library, CancellationToken.None)).Count);
        Assert.True(await store.RemoveAsync(first.Id, CancellationToken.None));
        Assert.False(await store.RemoveAsync(first.Id, CancellationToken.None));
        Assert.Single(await store.ListAsync(library, CancellationToken.None));
    }

    [Fact]
    public async Task ArtworkForLibrary_IncludesShowArtwork_OfThatLibraryOnly()
    {
        var library = Guid.NewGuid();
        var show = ShowMatch.Create(Guid.NewGuid(), library, "a show", "tmdb", "1", "A Show", null, null, Now);
        var other = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "b show", "tmdb", "2", "B Show", null, null, Now);
        _db.ShowMatches.AddRange(show, other);
        _db.ArtworkRecords.Add(ArtworkRecord.Create(Guid.NewGuid(), show.Id, ArtworkKind.Poster, Guid.NewGuid().ToString("N") + ".jpg", new string('a', 64), Now));
        _db.ArtworkRecords.Add(ArtworkRecord.Create(Guid.NewGuid(), other.Id, ArtworkKind.Poster, Guid.NewGuid().ToString("N") + ".jpg", new string('b', 64), Now));
        await _db.SaveChangesAsync();

        var records = await new EfArtworkStore(_db).ListForLibraryAsync(library, CancellationToken.None);

        var record = Assert.Single(records);
        Assert.Equal(show.Id, record.MetadataMatchId);
    }
}
