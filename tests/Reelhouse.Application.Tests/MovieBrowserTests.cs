using Reelhouse.Application.Catalog;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class MovieBrowserTests
{
    private static CatalogTitle Movie(string title, int? year, double? rating = null, string? collection = null, string[]? genres = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), title, year, false, false, DateTime.UtcNow, null, Guid.NewGuid(), genres, null, rating,
            collection, collection is null ? null : collection + " Collection");

    private static readonly CatalogTitle[] Movies =
    {
        Movie("Delta Run", 1988, 6.5, "Delta", new[] { "Action" }),
        Movie("Amber Night", 2021, null, genres: new[] { "Drama" }),
        Movie("Delta Run 2", 1992, 8.1, "Delta", new[] { "Action", "Drama" }),
        Movie("Lone Film", 1981, 7.0, "Lone"),
        Movie("No Year", null),
    };

    private static string[] Titles(BrowseQuery query) => MovieBrowser.Apply(Movies, query).Select(m => m.Title).ToArray();

    [Fact]
    public void Apply_CombinesSearchGenreAndDecade_AndKeepsTheArrivingOrderByDefault()
    {
        Assert.Equal(new[] { "Delta Run", "Lone Film" }, Titles(new BrowseQuery(Decade: 1980, Sort: BrowseSort.Recent)));
        Assert.Equal(new[] { "Delta Run 2" }, Titles(new BrowseQuery("delta", Genre: "drama", Sort: BrowseSort.Recent)));
        Assert.Empty(Titles(new BrowseQuery(Genre: "Dram")));
    }

    [Fact]
    public void Apply_SortsByRating_WithUnratedLast()
    {
        Assert.Equal(new[] { "Delta Run 2", "Lone Film", "Delta Run", "Amber Night", "No Year" }, Titles(new BrowseQuery(Sort: BrowseSort.Rating)));
    }

    [Fact]
    public void Collections_NeedTwoFilms_AreInReleaseOrder_AndDropTheSuffix()
    {
        var collection = Assert.Single(MovieBrowser.Collections(Movies));

        Assert.Equal("Delta", collection.Name);
        Assert.Equal(new[] { "Delta Run", "Delta Run 2" }, collection.Titles.Select(t => t.Title).ToArray());
    }

    [Fact]
    public void Decades_AreOldestFirst_CountEveryFilm_AndCapTheTitles()
    {
        var decades = MovieBrowser.Decades(Movies, 1);

        Assert.Equal(new[] { 1980, 1990, 2020 }, decades.Select(d => d.Decade).ToArray());
        Assert.Equal(2, decades[0].Count);
        Assert.Equal("Lone Film", Assert.Single(decades[0].Titles).Title);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(30d, null)]
    [InlineData(2820d, "47m")]
    [InlineData(6420d, "1h 47m")]
    public void Runtime_ReadsAsHoursAndMinutes(double? seconds, string? expected) =>
        Assert.Equal(expected, MovieBrowser.Runtime(seconds));

    [Fact]
    public void Parse_RoundsADecade_AndKeepsItInTheAddress()
    {
        var query = BrowseQuery.Parse(null, null, "rating", null, 1987);

        Assert.Equal(1980, query.Decade);
        Assert.True(query.HasFilters);
        Assert.Equal("?decade=1980&sort=rating", query.ToQueryString(1));
        Assert.Null(BrowseQuery.Parse(null, null, null, null, 99999).Decade);
    }
}
