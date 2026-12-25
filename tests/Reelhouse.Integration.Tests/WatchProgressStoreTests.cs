using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.Infrastructure.Playback;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Runs the progress store on real SQLite, so mapping and foreign key problems show up in tests.</summary>
public sealed class WatchProgressStoreTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private ReelhouseDbContext _db = null!;
    private string _ann = null!;
    private string _bob = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ReelhouseDbContext>().UseSqlite(_connection).Options;
        _db = new ReelhouseDbContext(options);
        _db.Database.EnsureCreated();

        var ann = new IdentityUser("ann");
        var bob = new IdentityUser("bob");
        _db.Users.AddRange(ann, bob);
        await _db.SaveChangesAsync();
        _ann = ann.Id;
        _bob = bob.Id;
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Save_CreatesThenUpdatesOneRowPerAccountAndFile()
    {
        var store = new EfWatchProgressStore(_db);
        var file = Guid.NewGuid();

        await store.SaveAsync(_ann, file, 100, 3600, false, Now, CancellationToken.None);
        await store.SaveAsync(_ann, file, 900, 3600, false, Now.AddMinutes(1), CancellationToken.None);
        await store.SaveAsync(_bob, file, 50, 3600, false, Now, CancellationToken.None);

        Assert.Equal(2, await _db.WatchProgress.CountAsync());
        Assert.Equal(900, (await store.FindAsync(_ann, file, CancellationToken.None))!.PositionSeconds);
        Assert.Equal(50, (await store.FindAsync(_bob, file, CancellationToken.None))!.PositionSeconds);
    }

    [Fact]
    public async Task InProgress_IsPerAccount_NewestFirst_AndLeavesOutWatchedAndBarelyStarted()
    {
        var store = new EfWatchProgressStore(_db);
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        await store.SaveAsync(_ann, older, 600, 3600, false, Now, CancellationToken.None);
        await store.SaveAsync(_ann, newer, 700, 3600, false, Now.AddMinutes(5), CancellationToken.None);
        await store.SaveAsync(_ann, Guid.NewGuid(), 3500, 3600, true, Now.AddMinutes(6), CancellationToken.None);
        await store.SaveAsync(_ann, Guid.NewGuid(), 10, 3600, false, Now.AddMinutes(7), CancellationToken.None);
        await store.SaveAsync(_bob, Guid.NewGuid(), 600, 3600, false, Now.AddMinutes(8), CancellationToken.None);

        var rows = await store.ListInProgressAsync(_ann, 60, 10, CancellationToken.None);

        Assert.Equal(new[] { newer, older }, rows.Select(r => r.MediaFileId).ToArray());
    }

    [Fact]
    public async Task ListForFiles_ReturnsOnlyTheAccountsRowsForThoseFiles()
    {
        var store = new EfWatchProgressStore(_db);
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        await store.SaveAsync(_ann, one, 100, 3600, false, Now, CancellationToken.None);
        await store.SaveAsync(_ann, two, 100, 3600, false, Now, CancellationToken.None);
        await store.SaveAsync(_bob, one, 100, 3600, false, Now, CancellationToken.None);

        var rows = await store.ListForFilesAsync(_ann, new[] { one }, CancellationToken.None);

        Assert.Equal(one, Assert.Single(rows).MediaFileId);
    }

    [Fact]
    public async Task DeletingAnAccount_DeletesItsProgress()
    {
        var store = new EfWatchProgressStore(_db);
        var file = Guid.NewGuid();
        await store.SaveAsync(_ann, file, 100, 3600, false, Now, CancellationToken.None);
        await store.SaveAsync(_bob, file, 100, 3600, false, Now, CancellationToken.None);

        _db.Users.Remove(await _db.Users.SingleAsync(u => u.Id == _ann));
        await _db.SaveChangesAsync();

        var left = await _db.WatchProgress.SingleAsync();
        Assert.Equal(_bob, left.UserId);
    }
}
