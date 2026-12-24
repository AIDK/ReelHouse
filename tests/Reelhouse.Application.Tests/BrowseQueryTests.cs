using Reelhouse.Application.Catalog;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class BrowseQueryTests
{
    [Fact]
    public void Parse_CleansTheSearchText()
    {
        var query = BrowseQuery.Parse("  harbor \t\n  nights  ", null, null);

        Assert.Equal("harbor nights", query.Search);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_EmptySearch_IsNull(string? text)
    {
        Assert.Null(BrowseQuery.Parse(text, null, null).Search);
        Assert.False(BrowseQuery.Parse(text, null, null).HasFilters);
    }

    [Fact]
    public void Parse_LimitsTheSearchLength()
    {
        var query = BrowseQuery.Parse(new string('a', 500), null, null);

        Assert.Equal(BrowseQuery.MaxSearchLength, query.Search!.Length);
    }

    [Theory]
    [InlineData(1799, null)]
    [InlineData(1800, 1800)]
    [InlineData(2026, 2026)]
    [InlineData(2201, null)]
    [InlineData(-5, null)]
    public void Parse_AcceptsOnlySensibleYears(int year, int? expected)
    {
        Assert.Equal(expected, BrowseQuery.Parse(null, year, null).Year);
    }

    [Theory]
    [InlineData(null, BrowseSort.Recent)]
    [InlineData("nonsense", BrowseSort.Recent)]
    [InlineData("recent", BrowseSort.Recent)]
    [InlineData("TITLE", BrowseSort.Title)]
    [InlineData("year", BrowseSort.Year)]
    public void Parse_ReadsTheSortOrder_AndFallsBackToRecent(string? text, BrowseSort expected)
    {
        Assert.Equal(expected, BrowseQuery.Parse(null, null, text).Sort);
    }

    [Fact]
    public void ToQueryString_KeepsTheChoices_AndLeavesOutDefaults()
    {
        Assert.Equal(string.Empty, new BrowseQuery(Sort: BrowseSort.Recent).ToQueryString(1));
        Assert.Equal("?page=3", new BrowseQuery(Sort: BrowseSort.Recent).ToQueryString(3));
        Assert.Equal("?q=a%20b&year=2020&sort=title&page=2", new BrowseQuery("a b", 2020, BrowseSort.Title).ToQueryString(2));
    }

    [Fact]
    public void EscapeLike_EscapesWildcardsAndTheEscapeCharacter()
    {
        Assert.Equal("100\\% a\\_b \\\\", BrowseQuery.EscapeLike("100% a_b \\"));
    }
}
