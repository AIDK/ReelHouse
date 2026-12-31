using Reelhouse.Application.Catalog;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class ShowCatalogServiceTests
{
    [Fact]
    public async Task ListShows_ListsOnlyMatchedShows_OfTvLibraries_InTitleOrder()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        var movies = env.AddLibrary("Movies", LibraryKind.Movies);
        env.AddFile(tv, "Harbor Show - S01E01.mkv");
        env.AddFile(tv, "Copper Field - S01E01.mkv");
        env.AddFile(tv, "Unmatched Show - S01E01.mkv");
        env.AddFile(movies, "Some Movie (2019).mkv");
        await Match(env, tv, "Harbor Show", "Harbor Show");
        await Match(env, tv, "Copper Field", "Copper Field");

        var page = await env.Catalog.ListShowsAsync(1, CancellationToken.None);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(new[] { "Copper Field", "Harbor Show" }, page.Items.Select(s => s.Title).ToArray());
        Assert.All(page.Items, s => Assert.Equal(1, s.EpisodeCount));
    }

    [Fact]
    public async Task ListShows_PagesAt48_AndClampsThePageNumber()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        for (var i = 1; i <= 50; i++)
        {
            var title = $"Show {i:00}";
            env.AddFile(tv, $"{title} - S01E01.mkv");
            await Match(env, tv, title, title);
        }

        var first = await env.Catalog.ListShowsAsync(1, CancellationToken.None);
        var second = await env.Catalog.ListShowsAsync(2, CancellationToken.None);
        var clamped = await env.Catalog.ListShowsAsync(-5, CancellationToken.None);

        Assert.Equal(48, first.Items.Count);
        Assert.Equal(2, second.Items.Count);
        Assert.Equal(50, first.TotalCount);
        Assert.Equal(2, first.PageCount);
        Assert.Equal(1, clamped.Page);
    }

    [Fact]
    public async Task ListShows_LeavesOutAMatchedShowWhoseFilesAreGone()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        var file = env.AddFile(tv, "Harbor Show - S01E01.mkv");
        await Match(env, tv, "Harbor Show", "Harbor Show");

        file.MarkMissing();

        Assert.Equal(0, (await env.Catalog.ListShowsAsync(1, CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task ListAllShows_CarriesEpisodes_AndTheRatingAndStatusFromTheProvider()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        env.AddFile(tv, "Harbor Show - S01E02.mkv");
        env.AddFile(tv, "Harbor Show - S01E01.mkv");
        env.Provider.Details = new MetadataCandidate("1", "Harbor Show", 2020, Rating: 7.5, Status: ShowStatus.Ended);
        await Match(env, tv, "Harbor Show", "Harbor Show");

        var entry = Assert.Single(await env.Catalog.ListAllShowsAsync(CancellationToken.None));

        Assert.Equal(7.5, entry.Show.Rating);
        Assert.Equal(ShowStatus.Ended, entry.Show.Status);
        Assert.Equal(new int?[] { 1, 2 }, entry.Episodes.Select(e => e.Episode).ToArray());
        Assert.Equal(ShowEnv.Now, entry.AddedUtc);
    }

    [Fact]
    public async Task RecentShows_ReturnsAtMostTheRequestedNumber()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        for (var i = 1; i <= 5; i++)
        {
            var title = $"Show {i}";
            env.AddFile(tv, $"{title} - S01E01.mkv");
            await Match(env, tv, title, title);
        }

        Assert.Equal(3, (await env.Catalog.RecentShowsAsync(3, CancellationToken.None)).Count);
        Assert.Empty(await env.Catalog.RecentShowsAsync(0, CancellationToken.None));
    }

    [Fact]
    public async Task FindShow_GroupsEpisodesBySeason_AndKeepsTheOverview()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        env.AddFile(tv, "Harbor Show - S01E01 - Pilot.mkv");
        env.AddFile(tv, "Harbor Show - S01E02 - Tide.mkv");
        env.AddFile(tv, "Harbor Show - S02E01 - Return.mkv");
        await Match(env, tv, "Harbor Show", "Harbor Show", overview: "A town by the sea.");
        var id = (await env.Catalog.ListShowsAsync(1, CancellationToken.None)).Items.Single().MatchId;

        var details = await env.Catalog.FindShowAsync(id, CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal("A town by the sea.", details!.Show.Overview);
        Assert.Equal(3, details.Show.EpisodeCount);
        Assert.Equal(new int?[] { 1, 2 }, details.Seasons.Select(s => s.Number).ToArray());
        Assert.Equal(new[] { 2, 1 }, details.Seasons.Select(s => s.Episodes.Count).ToArray());
    }

    [Fact]
    public async Task FindShow_ReturnsNull_ForAnUnknownId()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        env.AddFile(tv, "Harbor Show - S01E01.mkv");

        Assert.Null(await env.Catalog.FindShowAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ListShows_SearchesTitles_IgnoringCase_AndFiltersByYear()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        foreach (var (name, year) in new[] { ("Harbor Show", 2018), ("Copper Field", 2020), ("Harbor Lights", 2020) })
        {
            env.AddFile(tv, $"{name} - S01E01.mkv");
            await Match(env, tv, name, name, year: year);
        }

        var search = await env.Catalog.ListShowsAsync(1, new BrowseQuery("HARBOR"), CancellationToken.None);
        var both = await env.Catalog.ListShowsAsync(1, new BrowseQuery("harbor", 2020), CancellationToken.None);
        var none = await env.Catalog.ListShowsAsync(1, new BrowseQuery("zzz"), CancellationToken.None);

        Assert.Equal(new[] { "Harbor Lights", "Harbor Show" }, search.Items.Select(s => s.Title).ToArray());
        Assert.Equal("Harbor Lights", Assert.Single(both.Items).Title);
        Assert.Equal(0, none.TotalCount);
    }

    [Fact]
    public async Task ListShows_SortsByYearNewestFirst_AndListsTheYears()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        foreach (var (name, year) in new[] { ("Alpha Show", 2018), ("Beta Show", 2022), ("Gamma Show", 2018) })
        {
            env.AddFile(tv, $"{name} - S01E01.mkv");
            await Match(env, tv, name, name, year: year);
        }

        var byYear = await env.Catalog.ListShowsAsync(1, new BrowseQuery(Sort: BrowseSort.Year), CancellationToken.None);
        var years = await env.Catalog.ListYearsAsync(CancellationToken.None);

        Assert.Equal(new[] { "Beta Show", "Alpha Show", "Gamma Show" }, byYear.Items.Select(s => s.Title).ToArray());
        Assert.Equal(new[] { 2022, 2018 }, years.ToArray());
    }

    private static async Task Match(ShowEnv env, MediaLibrary library, string showTitle, string matchedTitle, string? overview = null, int year = 2018)
    {
        var key = Reelhouse.Domain.Metadata.ShowMatch.NormalizeKey(showTitle);
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate(Guid.NewGuid().ToString("N")[..8], matchedTitle, year, Overview: overview), CancellationToken.None);
    }
}
