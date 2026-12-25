using Reelhouse.Application.Artwork;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Tests.Artwork;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class ShowServiceTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "reelhouse-tests", "shows");
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ListShows_GroupsEpisodeFilesByShow_InTitleOrder()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show", "Season 1", "Harbor Show - S01E01 - Pilot.mkv");
        env.AddFile(library, "Harbor Show", "Season 1", "Harbor Show - S01E02 - Tide.mkv");
        env.AddFile(library, "Harbor Show", "Season 2", "Harbor Show - S02E01 - Return.mkv");
        env.AddFile(library, "Copper Field - S01E01.mkv");

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        Assert.Equal(new[] { "Copper Field", "Harbor Show" }, shows.Select(s => s.Title).ToArray());
        var harbor = shows[1];
        Assert.Equal(3, harbor.EpisodeCount);
        Assert.Equal(2, harbor.SeasonCount);
        Assert.Null(harbor.Match);
        Assert.Equal(1, shows[0].EpisodeCount);
    }

    [Fact]
    public async Task ListShows_IgnoresMissingFiles()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Harbor Show - S01E02.mkv").MarkMissing();

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        Assert.Equal(1, Assert.Single(shows).EpisodeCount);
    }

    [Fact]
    public async Task ListShows_SpellingsOfTheSameTitleShareOneGroup()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "harbor.show.S01E02.mkv");

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        Assert.Equal(2, Assert.Single(shows).EpisodeCount);
    }

    [Fact]
    public async Task ListShows_ACorrectionMovesAFileToAnotherShow()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var odd = env.AddFile(library, "Strange Name - S01E02.mkv");
        env.CorrectionRows.Add(MetadataOverride.Create(Guid.NewGuid(), odd.Id, "Harbor Show", null, null, null, Now));

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        var show = Assert.Single(shows);
        Assert.Equal(2, show.EpisodeCount);
    }

    [Fact]
    public async Task ListEpisodes_ReturnsOneShowsFiles_InSeasonAndEpisodeOrder()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S02E01 - Return.mkv");
        env.AddFile(library, "Harbor Show - S01E02 - Tide.mkv");
        env.AddFile(library, "Harbor Show - S01E01 - Pilot.mkv");
        env.AddFile(library, "Copper Field - S01E01.mkv");
        var key = ShowMatch.NormalizeKey("Harbor Show");

        var episodes = await env.Service.ListEpisodesAsync(library, key, CancellationToken.None);

        Assert.Equal(new (int?, int?)[] { (1, 1), (1, 2), (2, 1) }, episodes.Select(e => (e.Season, e.Episode)).ToArray());
        Assert.Equal("Pilot", episodes[0].Title, ignoreCase: true);
    }

    [Fact]
    public async Task FindNextEpisode_FollowsSeasonAndEpisodeOrder_AcrossSeasons_AndStaysInOneShow()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        var s2e1 = env.AddFile(library, "Harbor Show - S02E01 - Return.mkv");
        var s1e2 = env.AddFile(library, "Harbor Show - S01E02 - Tide.mkv");
        var s1e1 = env.AddFile(library, "Harbor Show - S01E01 - Pilot.mkv");
        var other = env.AddFile(library, "Copper Field - S01E01.mkv");
        env.AddFile(library, "Copper Field - S01E02.mkv");

        Assert.Equal(s1e2.Id, await env.Service.FindNextEpisodeAsync(library, s1e1.Id, CancellationToken.None));
        Assert.Equal(s2e1.Id, await env.Service.FindNextEpisodeAsync(library, s1e2.Id, CancellationToken.None));
        Assert.Null(await env.Service.FindNextEpisodeAsync(library, s2e1.Id, CancellationToken.None));
        Assert.NotEqual(s1e1.Id, await env.Service.FindNextEpisodeAsync(library, other.Id, CancellationToken.None));
        Assert.Null(await env.Service.FindNextEpisodeAsync(library, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ListShows_FlagsAShowThatHasABackdrop()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Title", 2001, BackdropPath: "/backdrop1.jpg"), CancellationToken.None);

        var show = Assert.Single(await env.Service.ListShowsAsync(library, CancellationToken.None));
        Assert.True(show.HasBackdrop);
        Assert.False(show.HasPoster);
    }

    [Fact]
    public async Task Confirm_StoresOneMatchForTheWholeShow_WithItsOverview()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Harbor Show - S01E02.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("77", "Harbor Show (TV)", 2018, Overview: "A town by the sea."), CancellationToken.None);

        var show = Assert.Single(await env.Service.ListShowsAsync(library, CancellationToken.None));
        Assert.NotNull(show.Match);
        Assert.Equal("Harbor Show (TV)", show.Match!.Title);
        Assert.Equal("A town by the sea.", show.Match.Overview);
        Assert.Equal(2, show.EpisodeCount);
        Assert.Single(env.ShowRows);
    }

    [Fact]
    public async Task Confirm_TwiceReplacesTheMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "First", 2001), CancellationToken.None);
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("2", "Second", 2002), CancellationToken.None);

        var match = Assert.Single(env.ShowRows);
        Assert.Equal("2", match.ProviderId);
        Assert.Equal("Second", match.Title);
    }

    [Fact]
    public async Task Confirm_InAMovieLibrary_IsRefused()
    {
        var env = new ShowEnv();
        var movies = MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, Root, Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Service.ConfirmAsync(movies, "key", new MetadataCandidate("1", "Title", 2000), CancellationToken.None));
    }

    [Fact]
    public async Task Confirm_FetchesArtworkForTheShowMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Title", 2001, PosterPath: "/poster1.jpg"), CancellationToken.None);

        var match = Assert.Single(env.ShowRows);
        Assert.Contains(env.ArtRows, r => r.MetadataMatchId == match.Id && r.Kind == ArtworkKind.Poster);
        Assert.True((await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().HasPoster);
    }

    [Fact]
    public async Task Refresh_BypassesTheCache_AndUpdatesTheOverview()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("77", "Old Title", 2018, Overview: "Old."), CancellationToken.None);
        env.Provider.Details = new MetadataCandidate("77", "New Title", 2019, Overview: "Fresh.");

        var result = await env.Service.RefreshAsync(library, key, CancellationToken.None);

        Assert.True(result.Changed);
        Assert.True(env.Provider.LastDetailsBypassedCache);
        Assert.Equal(MetadataKind.TvShow, env.Provider.LastDetailsKind);
        var match = Assert.Single(env.ShowRows);
        Assert.Equal("New Title", match.Title);
        Assert.Equal("Fresh.", match.Overview);
    }

    [Fact]
    public async Task Refresh_WithoutAMatch_ReturnsFalse_AndNeverCallsTheProvider()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();

        var result = await env.Service.RefreshAsync(library, "harbor show", CancellationToken.None);

        Assert.False(result.Changed);
        Assert.Equal(0, env.Provider.DetailsCalls);
    }

    [Fact]
    public async Task Refresh_WhenTheProviderDropsTheShow_KeepsTheMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("77", "Kept Title", 2018), CancellationToken.None);
        env.Provider.Details = null;

        await Assert.ThrowsAsync<MetadataProviderException>(() => env.Service.RefreshAsync(library, key, CancellationToken.None));

        Assert.Equal("Kept Title", Assert.Single(env.ShowRows).Title);
    }

    [Fact]
    public async Task Unmatch_RemovesTheMatchAndItsArtwork()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var key = (await env.Service.ListShowsAsync(library, CancellationToken.None)).Single().ShowKey;
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Title", 2001, PosterPath: "/poster1.jpg"), CancellationToken.None);

        Assert.True(await env.Service.UnmatchAsync(library, key, CancellationToken.None));

        Assert.Empty(env.ShowRows);
        Assert.Empty(env.ArtRows);
        Assert.False(await env.Service.UnmatchAsync(library, key, CancellationToken.None));
    }

    [Fact]
    public async Task Search_UsesTheTvKind_AndRanksTheAnswers()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.Provider.Candidates = [new MetadataCandidate("77", "Harbor Show", 2018), new MetadataCandidate("78", "Other", 2000)];

        var ranked = await env.Service.SearchAsync(library, "Harbor Show", 2018, CancellationToken.None);

        Assert.Equal(MetadataKind.TvShow, env.Provider.LastSearchKind);
        Assert.Equal("77", ranked[0].Candidate.ProviderId);
        Assert.True(ranked[0].IsBestMatch);
    }
}
