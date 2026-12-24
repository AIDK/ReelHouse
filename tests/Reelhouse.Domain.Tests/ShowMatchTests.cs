using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class ShowMatchTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("The Example Show", "the example show")]
    [InlineData("The.Example_Show", "the example show")]
    [InlineData("  the   EXAMPLE -- show!  ", "the example show")]
    [InlineData("Show: Part 2 (2020)", "show part 2 2020")]
    public void NormalizeKey_MakesDifferentSpellingsShareAKey(string title, string expected)
    {
        Assert.Equal(expected, ShowMatch.NormalizeKey(title));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-- !! --")]
    public void NormalizeKey_ReturnsEmpty_WhenNothingIsLeft(string? title)
    {
        Assert.Equal(string.Empty, ShowMatch.NormalizeKey(title));
    }

    [Fact]
    public void NormalizeKey_CapsTheLength()
    {
        var key = ShowMatch.NormalizeKey(new string('a', ShowMatch.MaxKeyLength + 50));

        Assert.Equal(ShowMatch.MaxKeyLength, key.Length);
    }

    [Fact]
    public void Create_RejectsEmptyIds_AndNonUtcTimes()
    {
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.Empty, Guid.NewGuid(), "key", "tmdb", "1", "Title", 2020, null, Now));
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.Empty, "key", "tmdb", "1", "Title", 2020, null, Now));
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Title", 2020, null, DateTime.Now));
    }

    [Fact]
    public void Create_RejectsBlankOrTooLongText_AndBadYears()
    {
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), " ", "tmdb", "1", "Title", 2020, null, Now));
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", " ", "Title", 2020, null, Now));
        Assert.Throws<ArgumentException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", new string('x', ShowMatch.MaxTitleLength + 1), 2020, null, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Title", 1700, null, Now));
    }

    [Fact]
    public void Create_TrimsText_AndKeepsTheOverview()
    {
        var match = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), " key ", " tmdb ", " 1 ", "  Title  ", 2020, "  A short story.  ", Now);

        Assert.Equal("key", match.ShowKey);
        Assert.Equal("tmdb", match.Provider);
        Assert.Equal("1", match.ProviderId);
        Assert.Equal("Title", match.Title);
        Assert.Equal("A short story.", match.Overview);
        Assert.Equal(Now, match.ConfirmedUtc);
        Assert.Equal(Now, match.RefreshedUtc);
    }

    [Fact]
    public void Overview_BlankBecomesNull_AndLongTextIsCut()
    {
        var blank = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Title", null, "   ", Now);
        var long_ = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Title", null, new string('x', ShowMatch.MaxOverviewLength + 200), Now);

        Assert.Null(blank.Overview);
        Assert.Equal(ShowMatch.MaxOverviewLength, long_.Overview!.Length);
    }

    [Fact]
    public void Confirm_ReplacesTheShow_AndResetsBothDates()
    {
        var later = Now.AddDays(1);
        var match = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Old", 2000, "Old story.", Now);

        match.Confirm("2", "New", 2010, "New story.", later);

        Assert.Equal("2", match.ProviderId);
        Assert.Equal("New", match.Title);
        Assert.Equal(2010, match.Year);
        Assert.Equal("New story.", match.Overview);
        Assert.Equal(later, match.ConfirmedUtc);
        Assert.Equal(later, match.RefreshedUtc);
        Assert.Equal("key", match.ShowKey);
    }

    [Fact]
    public void Refresh_KeepsTheProviderId_AndOnlyMovesTheRefreshDate()
    {
        var later = Now.AddDays(1);
        var match = ShowMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "key", "tmdb", "1", "Old", 2000, null, Now);

        match.Refresh("Renamed", 2001, "Fresh story.", later);

        Assert.Equal("1", match.ProviderId);
        Assert.Equal("Renamed", match.Title);
        Assert.Equal("Fresh story.", match.Overview);
        Assert.Equal(Now, match.ConfirmedUtc);
        Assert.Equal(later, match.RefreshedUtc);
    }

    [Fact]
    public void MetadataMatch_StoresAnOverview()
    {
        var match = MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, "Title", 2020, Now, "  A story.  ");

        Assert.Equal("A story.", match.Overview);

        match.Refresh("Title", 2020, Now.AddDays(1), "Another story.");

        Assert.Equal("Another story.", match.Overview);
    }
}
