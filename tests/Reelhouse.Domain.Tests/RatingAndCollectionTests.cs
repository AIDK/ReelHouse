using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class RatingAndCollectionTests
{
    private static MetadataMatch Match() =>
        MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "100", MediaKind.Movie, "Delta Run", 1988, DateTime.UtcNow);

    [Fact]
    public void DetailsWithoutARating_LeaveWhatIsStored()
    {
        var match = Match();
        match.SetRatingAndCollection(7.5, "9", "Delta Collection");

        match.SetRatingAndCollection(null, null, null);

        Assert.Equal(7.5, match.VoteAverage);
        Assert.Equal("9", match.CollectionId);
    }

    [Fact]
    public void ARating_ReplacesTheCollection_AndIsKeptInRange()
    {
        var match = Match();
        match.SetRatingAndCollection(7.5, "9", "Delta Collection");

        match.SetRatingAndCollection(42, null, null);

        Assert.Equal(10, match.VoteAverage);
        Assert.Null(match.CollectionId);
        Assert.Null(match.CollectionName);
    }

    [Fact]
    public void ConfirmingADifferentTitle_ClearsRatingAndCollection()
    {
        var match = Match();
        match.SetRatingAndCollection(7.5, "9", "Delta Collection");

        match.Confirm("200", MediaKind.Movie, "Other", 1990, DateTime.UtcNow);

        Assert.Null(match.VoteAverage);
        Assert.Null(match.CollectionId);
    }
}
