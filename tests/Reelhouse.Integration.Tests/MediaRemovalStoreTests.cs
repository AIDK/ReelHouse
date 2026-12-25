using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Libraries;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class MediaRemovalStoreTests : IAsyncLifetime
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

    private MediaFile AddFile(string name)
    {
        var file = MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), Path.Combine(Path.GetTempPath(), "reelhouse-removal", name), 1, Now, Now);
        _db.MediaFiles.Add(file);
        _db.MetadataMatches.Add(MetadataMatch.Create(Guid.NewGuid(), file.Id, "tmdb", "1", MediaKind.Movie, name, 2019, Now));
        _db.MetadataOverrides.Add(MetadataOverride.Create(Guid.NewGuid(), file.Id, "Fixed", null, null, null, Now));
        return file;
    }

    [Fact]
    public async Task RemoveRecords_RemovesFileMatchCorrectionAndProgress_ForTheGivenFilesOnly()
    {
        var gone = AddFile("Gone");
        var kept = AddFile("Kept");
        var user = new Microsoft.AspNetCore.Identity.IdentityUser("tester");
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        _db.WatchProgress.Add(Reelhouse.Domain.Playback.WatchProgress.Create(user.Id, gone.Id, 10, 100, false, Now));
        _db.WatchProgress.Add(Reelhouse.Domain.Playback.WatchProgress.Create(user.Id, kept.Id, 10, 100, false, Now));
        await _db.SaveChangesAsync();

        await new EfMediaRemovalStore(_db).RemoveRecordsAsync(new[] { gone.Id }, CancellationToken.None);

        Assert.Equal(new[] { kept.Id }, await _db.MediaFiles.Select(f => f.Id).ToListAsync());
        Assert.Equal(new[] { kept.Id }, await _db.MetadataMatches.Select(m => m.MediaFileId).ToListAsync());
        Assert.Equal(new[] { kept.Id }, await _db.MetadataOverrides.Select(o => o.MediaFileId).ToListAsync());
        Assert.Equal(new[] { kept.Id }, await _db.WatchProgress.Select(p => p.MediaFileId).ToListAsync());
    }
}
