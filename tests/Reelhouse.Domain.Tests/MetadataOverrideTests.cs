using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests.Metadata;

public sealed class MetadataOverrideTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 11, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CorrectionKeepsGivenValues()
    {
        var item = MetadataOverride.Create(Guid.NewGuid(), Guid.NewGuid(), "  Harbor Lights ", 2026, null, null, Now);

        Assert.Equal("Harbor Lights", item.Title);
        Assert.Equal(2026, item.Year);
    }

    [Fact]
    public void EmptyCorrectionIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            MetadataOverride.Create(Guid.NewGuid(), Guid.NewGuid(), " ", null, null, null, Now));
    }

    [Fact]
    public void LocalTimeIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            MetadataOverride.Create(Guid.NewGuid(), Guid.NewGuid(), "Title", null, null, null, DateTime.Now));
    }

    [Fact]
    public void YearOutOfRangeIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MetadataOverride.Create(Guid.NewGuid(), Guid.NewGuid(), null, 1500, null, null, Now));
    }
}
