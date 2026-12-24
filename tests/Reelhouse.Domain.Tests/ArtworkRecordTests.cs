using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class ArtworkRecordTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private static readonly string Hash = new('a', ArtworkRecord.SourceHashLength);

    [Fact]
    public void Create_AcceptsAGeneratedFileName()
    {
        var record = ArtworkRecord.Create(Guid.NewGuid(), Guid.NewGuid(), ArtworkKind.Poster, new string('b', 32) + ".jpg", Hash, Now);

        Assert.Equal(ArtworkKind.Poster, record.Kind);
    }

    [Theory]
    [InlineData("../secret.jpg")]
    [InlineData("C:\\Windows\\x.jpg")]
    [InlineData("poster.jpg")]
    [InlineData("abc.png")]
    public void Create_RefusesFileNamesOutsideThePattern(string fileName)
    {
        Assert.Throws<ArgumentException>(() =>
            ArtworkRecord.Create(Guid.NewGuid(), Guid.NewGuid(), ArtworkKind.Poster, fileName, Hash, Now));
    }

    [Fact]
    public void Create_RefusesABadHash()
    {
        Assert.Throws<ArgumentException>(() =>
            ArtworkRecord.Create(Guid.NewGuid(), Guid.NewGuid(), ArtworkKind.Poster, new string('b', 32) + ".jpg", "XYZ", Now));
    }
}
