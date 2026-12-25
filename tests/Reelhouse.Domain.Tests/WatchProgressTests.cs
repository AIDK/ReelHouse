using Reelhouse.Domain.Playback;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class WatchProgressTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_KeepsTheValues()
    {
        var file = Guid.NewGuid();

        var row = WatchProgress.Create("user-1", file, 120, 3600, false, Now);

        Assert.Equal("user-1", row.UserId);
        Assert.Equal(file, row.MediaFileId);
        Assert.Equal(120, row.PositionSeconds);
        Assert.Equal(3600, row.DurationSeconds);
        Assert.False(row.Watched);
        Assert.Equal(Now, row.UpdatedUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RequiresAUser(string userId)
    {
        Assert.Throws<ArgumentException>(() => WatchProgress.Create(userId, Guid.NewGuid(), 1, 10, false, Now));
    }

    [Fact]
    public void Create_RejectsAnOverlongUserId()
    {
        Assert.Throws<ArgumentException>(() => WatchProgress.Create(new string('x', WatchProgress.MaxUserIdLength + 1), Guid.NewGuid(), 1, 10, false, Now));
    }

    [Fact]
    public void Create_RequiresAFile()
    {
        Assert.Throws<ArgumentException>(() => WatchProgress.Create("user-1", Guid.Empty, 1, 10, false, Now));
    }

    [Fact]
    public void Update_ChangesPositionWatchedAndTime()
    {
        var row = WatchProgress.Create("user-1", Guid.NewGuid(), 120, 3600, false, Now);

        row.Update(3500, 3600, true, Now.AddHours(1));

        Assert.Equal(3500, row.PositionSeconds);
        Assert.True(row.Watched);
        Assert.Equal(Now.AddHours(1), row.UpdatedUtc);
    }
}
