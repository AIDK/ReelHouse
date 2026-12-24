using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class MetadataMatchTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_RequiresIdsAndUtcTime()
    {
        Assert.Throws<ArgumentException>(() => MetadataMatch.Create(Guid.Empty, Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, "Title", 2020, Now));
        Assert.Throws<ArgumentException>(() => MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, "Title", 2020, DateTime.Now));
    }

    [Fact]
    public void Create_RejectsBlankOrLongText()
    {
        Assert.Throws<ArgumentException>(() => MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", " ", MediaKind.Movie, "Title", 2020, Now));
        Assert.Throws<ArgumentException>(() => MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, new string('x', MetadataMatch.MaxTitleLength + 1), 2020, Now));
    }

    [Fact]
    public void Create_RejectsYearsOutsideRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, "Title", 1700, Now));
    }

    [Fact]
    public void Confirm_ReplacesTheProviderTitleAndKeepsTheRecord()
    {
        var id = Guid.NewGuid();
        var match = MetadataMatch.Create(id, Guid.NewGuid(), "tmdb", "100", MediaKind.Movie, "First", 2000, Now);

        match.Confirm("200", MediaKind.TvShow, "Second", null, Now.AddHours(1));

        Assert.Equal(id, match.Id);
        Assert.Equal("200", match.ProviderId);
        Assert.Equal(MediaKind.TvShow, match.Kind);
        Assert.Equal("Second", match.Title);
        Assert.Null(match.Year);
        Assert.Equal(Now.AddHours(1), match.ConfirmedUtc);
    }

    [Fact]
    public void Refresh_UpdatesTitleAndYear_ButNotConfirmedTime()
    {
        var match = MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "100", MediaKind.Movie, "Old", 2000, Now);

        match.Refresh("New", 2001, Now.AddDays(1));

        Assert.Equal("New", match.Title);
        Assert.Equal(2001, match.Year);
        Assert.Equal(Now, match.ConfirmedUtc);
        Assert.Equal(Now.AddDays(1), match.RefreshedUtc);
    }
}
