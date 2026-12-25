using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class EpisodeInfoTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

    private static EpisodeInfo Make(string? still = "/a.jpg") =>
        EpisodeInfo.Create(Guid.NewGuid(), Guid.NewGuid(), "77", 1, 2, "  Tide  ", "  Words  ", "2018-01-05", still, Now);

    [Fact]
    public void Create_TrimsTextAndStartsWithoutAStillFile()
    {
        var info = Make();

        Assert.Equal("Tide", info.Title);
        Assert.Equal("Words", info.Overview);
        Assert.False(info.HasStill);
    }

    [Fact]
    public void Create_RejectsAnEmptyTitleOrNegativeNumbers()
    {
        Assert.ThrowsAny<ArgumentException>(() => EpisodeInfo.Create(Guid.NewGuid(), Guid.NewGuid(), "77", 1, 2, " ", null, null, null, Now));
        Assert.ThrowsAny<ArgumentException>(() => EpisodeInfo.Create(Guid.NewGuid(), Guid.NewGuid(), "77", -1, 2, "T", null, null, null, Now));
    }

    [Fact]
    public void SetStill_AcceptsOnlyValidFileNames()
    {
        var info = Make();

        info.SetStill(Guid.NewGuid().ToString("N") + ".jpg");
        Assert.True(info.HasStill);
        Assert.ThrowsAny<ArgumentException>(() => info.SetStill("../x.jpg"));
    }

    [Fact]
    public void Update_WithANewStillPath_ForgetsTheOldStillFile()
    {
        var info = Make();
        info.SetStill(Guid.NewGuid().ToString("N") + ".jpg");

        info.Update("Tide", null, null, "/b.jpg", Now);
        Assert.False(info.HasStill);

        info.SetStill(Guid.NewGuid().ToString("N") + ".jpg");
        info.Update("Tide 2", null, null, "/b.jpg", Now);
        Assert.True(info.HasStill);
    }
}
