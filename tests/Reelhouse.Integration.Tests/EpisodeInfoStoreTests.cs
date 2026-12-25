using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Metadata;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Runs the episode details store on real SQLite, so mapping, the unique index and the cascade are checked.</summary>
public sealed class EpisodeInfoStoreTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private ReelhouseDbContext _db = null!;

    public Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new ReelhouseDbContext(new DbContextOptionsBuilder<ReelhouseDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<ShowMatch> AddShowAsync()
    {
        var show = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "harbor show", "tmdb", "77", "Harbor Show", 2018, null, Now);
        _db.ShowMatches.Add(show);
        await _db.SaveChangesAsync();
        return show;
    }

    private static EpisodeInfo Info(Guid showId, int season, int episode, string title = "Arrival") =>
        EpisodeInfo.Create(Guid.NewGuid(), showId, "77", season, episode, title, "Words.", "2018-01-05", "/a.jpg", Now);

    [Fact]
    public async Task SaveAndFind_RoundTrips_AndUpdatesInPlace()
    {
        var show = await AddShowAsync();
        var store = new EfEpisodeInfoStore(_db);
        var info = Info(show.Id, 1, 1);
        await store.SaveAsync(info, CancellationToken.None);
        info.SetStill(Guid.NewGuid().ToString("N") + ".jpg");
        await store.SaveAsync(info, CancellationToken.None);

        var found = await new EfEpisodeInfoStore(_db).FindAsync(show.Id, 1, 1, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal("Arrival", found.Title);
        Assert.True(found.HasStill);
        Assert.Equal(found.Id, (await store.FindByIdAsync(found.Id, CancellationToken.None))!.Id);
        Assert.Single(await store.ListAsync(show.Id, CancellationToken.None));
    }

    [Fact]
    public async Task TwoRowsForTheSameEpisode_AreRefused()
    {
        var show = await AddShowAsync();
        var store = new EfEpisodeInfoStore(_db);
        await store.SaveAsync(Info(show.Id, 1, 1), CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(() => store.SaveAsync(Info(show.Id, 1, 1, "Copy"), CancellationToken.None));
    }

    [Fact]
    public async Task DeletingTheShowMatch_DeletesItsEpisodeDetails()
    {
        var show = await AddShowAsync();
        var store = new EfEpisodeInfoStore(_db);
        await store.SaveAsync(Info(show.Id, 1, 1), CancellationToken.None);
        await store.SaveAsync(Info(show.Id, 1, 2, "Tide"), CancellationToken.None);

        _db.ShowMatches.Remove(show);
        await _db.SaveChangesAsync();

        Assert.Empty(await _db.EpisodeInfos.ToListAsync());
    }

    [Fact]
    public async Task Remove_DeletesTheGivenRowsOnly()
    {
        var show = await AddShowAsync();
        var store = new EfEpisodeInfoStore(_db);
        var one = Info(show.Id, 1, 1);
        var two = Info(show.Id, 1, 2, "Tide");
        await store.SaveAsync(one, CancellationToken.None);
        await store.SaveAsync(two, CancellationToken.None);

        await store.RemoveAsync(new[] { one }, CancellationToken.None);

        Assert.Equal(two.Id, Assert.Single(await store.ListAsync(show.Id, CancellationToken.None)).Id);
    }
}
