using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class EpisodeInfoServiceTests
{
    private static async Task<(ShowEnv Env, MediaLibrary Library, string Key)> Setup(string providerId = "77")
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Harbor Show - S01E02.mkv");
        env.AddFile(library, "Harbor Show - S02E01.mkv");
        var key = ShowMatch.NormalizeKey("Harbor Show");
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate(providerId, "Harbor Show", 2018), CancellationToken.None);
        env.Provider.Seasons[1] = new[]
        {
            new EpisodeCandidate(1, "Arrival", "A boat comes in.", "2018-01-05", "/a1.jpg"),
            new EpisodeCandidate(2, "Tide", null, null, null),
            new EpisodeCandidate(3, "Not in library", null, null, null),
        };
        env.Provider.Seasons[2] = new[] { new EpisodeCandidate(1, "Return", "Back again.", "2019-02-01", "/b1.jpg") };
        return (env, library, key);
    }

    [Fact]
    public async Task Sync_StoresDetailsForEverySeasonInTheLibrary()
    {
        var (env, library, key) = await Setup();

        var result = await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        Assert.Equal(4, result.Episodes);
        Assert.Equal(2, result.Stills);
        Assert.Contains(env.EpisodeRows, r => r.Season == 1 && r.Episode == 1 && r.Title == "Arrival" && r.HasStill);
        Assert.Equal(new[] { 1, 2 }, env.Provider.SeasonCalls.Select(c => c.Season).ToArray());
    }

    [Fact]
    public async Task Sync_AfterwardsFetchesNothingAgain_UnlessRefreshed()
    {
        var (env, library, key) = await Setup();
        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        env.Provider.SeasonCalls.Clear();

        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        Assert.Empty(env.Provider.SeasonCalls);

        env.Provider.Seasons[1] = new[] { new EpisodeCandidate(1, "Arrival (new)", null, null, "/a1.jpg") };
        await env.Episodes.SyncShowAsync(library, key, refresh: true, CancellationToken.None);

        Assert.Equal(2, env.Provider.SeasonCalls.Count);
        Assert.All(env.Provider.SeasonCalls, c => Assert.True(c.Bypass));
        Assert.Contains(env.EpisodeRows, r => r.Season == 1 && r.Episode == 1 && r.Title == "Arrival (new)");
    }

    [Fact]
    public async Task Sync_FetchesAgainWhenANewEpisodeFileAppears()
    {
        var (env, library, key) = await Setup();
        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        env.Provider.SeasonCalls.Clear();
        env.AddFile(library, "Harbor Show - S01E04.mkv");

        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        Assert.Equal(new[] { 1 }, env.Provider.SeasonCalls.Select(c => c.Season).ToArray());
    }

    [Fact]
    public async Task Sync_StillThatFailsIsRetriedNextRun()
    {
        var (env, library, key) = await Setup();
        env.Images.Respond = (_, _) => throw new Reelhouse.Application.Artwork.ArtworkException("down");

        var first = await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        Assert.Equal(0, first.Stills);
        Assert.All(env.EpisodeRows, r => Assert.False(r.HasStill));

        env.Images.Respond = (_, _) => new Reelhouse.Application.Artwork.DownloadedImage(new byte[] { 1 }, "image/jpeg");
        var second = await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        Assert.Equal(2, second.Stills);
    }

    [Fact]
    public async Task Sync_DetailsOfAnotherProviderShowAreReplaced()
    {
        var (env, library, key) = await Setup("77");
        var match = env.ShowRows.Single();
        env.EpisodeRows.Add(EpisodeInfo.Create(Guid.NewGuid(), match.Id, "99", 1, 1, "From another show", null, null, null, ShowEnv.Now));

        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        Assert.DoesNotContain(env.EpisodeRows, r => r.ProviderId == "99");
        Assert.Contains(env.EpisodeRows, r => r.Season == 1 && r.Episode == 1 && r.Title == "Arrival");
    }

    [Fact]
    public async Task RemoveForShow_DeletesRowsAndStills()
    {
        var (env, library, key) = await Setup();
        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        Assert.NotEmpty(env.StillFolder.Files);

        await env.Episodes.RemoveForShowAsync(env.ShowRows.Single().Id, CancellationToken.None);

        Assert.Empty(env.EpisodeRows);
        Assert.Empty(env.StillFolder.Files);
    }

    [Fact]
    public async Task Sync_DoesNothingForAShowWithoutAMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");

        var result = await env.Episodes.SyncLibraryAsync(library, refresh: false, CancellationToken.None);

        Assert.Equal(EpisodeSyncResult.None, result);
        Assert.Empty(env.Provider.SeasonCalls);
    }

    [Fact]
    public async Task Sync_SeasonThatTheProviderDoesNotKnowIsSkipped()
    {
        var (env, library, key) = await Setup();
        env.Provider.Seasons.Remove(2);

        var result = await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        Assert.Equal(3, result.Episodes);
    }

    [Fact]
    public async Task FindShow_ShowsTheProviderTitleSummaryAndStill()
    {
        var (env, library, key) = await Setup();
        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);
        var matchId = env.ShowRows.Single().Id;

        var details = await env.Catalog.FindShowAsync(matchId, CancellationToken.None);

        var first = details!.Seasons.Single(s => s.Number == 1).Episodes.Single(e => e.Episode == 1);
        Assert.Equal("Arrival", first.Title);
        Assert.Equal("A boat comes in.", first.Overview);
        Assert.True(first.HasStill);
        Assert.NotNull(first.InfoId);
        Assert.NotNull(await env.Episodes.GetStillAsync(first.InfoId!.Value, CancellationToken.None));
    }

    [Fact]
    public async Task GetStill_ReturnsNullForAnUnknownId()
    {
        var env = new ShowEnv();

        Assert.Null(await env.Episodes.GetStillAsync(Guid.NewGuid(), CancellationToken.None));
    }
}
