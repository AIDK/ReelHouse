using Reelhouse.Application.Catalog;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class GenreTests
{
    [Fact]
    public void BrowseQuery_ReadsAndWritesTheGenre()
    {
        var query = BrowseQuery.Parse(null, null, null, "  Drama|x ");

        Assert.Equal("Dramax", query.Genre);
        Assert.True(query.HasFilters);
        Assert.Equal("?genre=Dramax", query.ToQueryString(1));
        Assert.Null(BrowseQuery.Parse(null, null, null, " ").Genre);
    }

    [Fact]
    public async Task ShowConfirm_StoresGenres_AndTheCatalogFiltersAndListsThem()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Copper Field - S01E01.mkv");
        await env.Service.ConfirmAsync(library, ShowMatch.NormalizeKey("Harbor Show"), new MetadataCandidate("1", "Harbor Show", 2018, Genres: new[] { "Drama", "Mystery" }), CancellationToken.None);
        await env.Service.ConfirmAsync(library, ShowMatch.NormalizeKey("Copper Field"), new MetadataCandidate("2", "Copper Field", 2019, Genres: new[] { "Comedy" }), CancellationToken.None);

        var filtered = await env.Catalog.ListShowsAsync(1, new BrowseQuery(Genre: "mystery"), CancellationToken.None);
        var genres = await env.Catalog.ListGenresAsync(CancellationToken.None);

        Assert.Equal("Harbor Show", Assert.Single(filtered.Items).Title);
        Assert.Equal(new[] { "Drama", "Mystery" }, filtered.Items[0].Genres);
        Assert.Equal(new[] { "Comedy", "Drama", "Mystery" }, genres.ToArray());
    }

    [Fact]
    public async Task ConfirmWithoutGenres_KeepsEarlierGenres()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = ShowMatch.NormalizeKey("Harbor Show");
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Harbor Show", 2018, Genres: new[] { "Drama" }), CancellationToken.None);

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Harbor Show", 2018), CancellationToken.None);

        Assert.Equal("|Drama|", env.ShowRows.Single().Genres);
    }

    [Fact]
    public async Task ShowBackfill_FillsOnlyMatchesWithoutGenres_AndRespectsTheLimit()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Copper Field - S01E01.mkv");
        await env.Service.ConfirmAsync(library, ShowMatch.NormalizeKey("Harbor Show"), new MetadataCandidate("1", "Harbor Show", 2018), CancellationToken.None);
        await env.Service.ConfirmAsync(library, ShowMatch.NormalizeKey("Copper Field"), new MetadataCandidate("2", "Copper Field", 2019, Genres: new[] { "Comedy" }), CancellationToken.None);
        env.Provider.Details = new MetadataCandidate("1", "Harbor Show", 2018, Genres: new[] { "Drama" });

        var callsBefore = env.Provider.DetailsCalls; // Confirming asks for details too (rating and status).

        var limited = await env.Service.BackfillGenresAsync(library, 0, CancellationToken.None);
        var filled = await env.Service.BackfillGenresAsync(library, 10, CancellationToken.None);
        var again = await env.Service.BackfillGenresAsync(library, 10, CancellationToken.None);

        Assert.Equal(0, limited);
        Assert.Equal(1, filled);
        Assert.Equal(0, again);
        Assert.Equal(1, env.Provider.DetailsCalls - callsBefore);
        Assert.Equal("|Drama|", env.ShowRows.Single(r => r.Title == "Harbor Show").Genres);
        Assert.Equal("|Comedy|", env.ShowRows.Single(r => r.Title == "Copper Field").Genres);
    }

    [Fact]
    public async Task MovieBackfill_FillsGenresForOldMatches()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Matching.ConfirmAsync(file, library, new MetadataCandidate("9", "Harbor Lights", 2019), CancellationToken.None);
        env.Provider.Details = new MetadataCandidate("9", "Harbor Lights", 2019, Genres: new[] { "Thriller" });

        var filled = await env.Matching.BackfillGenresAsync(library, 10, CancellationToken.None);

        Assert.Equal(1, filled);
        Assert.Equal("|Thriller|", env.MatchRows.Single().Genres);
    }
}
