using Reelhouse.Application.Metadata;
using Reelhouse.Application.Tests.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class AutoMatchRulesTests
{
    private static MetadataCandidate Movie(string title, int? year, string? original = null) =>
        new(Guid.NewGuid().ToString("N"), title, year, original);

    private static bool Clear(string title, int? year, params MetadataCandidate[] answers) =>
        AutoMatchRules.IsClear(CandidateRanker.Rank(answers, title, year), title, year);

    [Fact]
    public void ExactTitleAndYear_IsClear()
    {
        Assert.True(Clear("Harbor Lights", 2019, Movie("Harbor Lights", 2019)));
    }

    [Fact]
    public void ExactTitle_IgnoresCaseAndPunctuation()
    {
        Assert.True(Clear("harbor lights", 2019, Movie("Harbor Lights!", 2019)));
    }

    [Fact]
    public void TheOriginalTitleCounts()
    {
        Assert.True(Clear("Les Phares", 2019, Movie("Harbor Lights", 2019, original: "Les Phares")));
    }

    [Fact]
    public void ADifferentYear_IsNotClear_EvenWithTheSameTitle()
    {
        Assert.False(Clear("Harbor Lights", 2019, Movie("Harbor Lights", 2018)));
    }

    [Fact]
    public void ATitleThatOnlyContainsTheOther_IsNotClear()
    {
        Assert.False(Clear("Harbor", 2019, Movie("Harbor Lights", 2019)));
        Assert.False(Clear("Harbor Lights Returns", 2019, Movie("Harbor Lights", 2019)));
    }

    [Fact]
    public void WithoutAYear_OneExactAnswerIsClear_ButTwoAreNot()
    {
        Assert.True(Clear("Harbor Show", null, Movie("Harbor Show", 2018), Movie("Harbor Show Extras", 2018)));
        Assert.False(Clear("Harbor Show", null, Movie("Harbor Show", 2018), Movie("Harbor Show", 1984)));
    }

    [Fact]
    public void WithAYear_AnOlderRemakeWithTheSameTitleDoesNotBlock()
    {
        Assert.True(Clear("Harbor Lights", 2019, Movie("Harbor Lights", 1984), Movie("Harbor Lights", 2019)));
    }

    [Fact]
    public void TwoAnswersThatFitEquallyWell_AreNotClear()
    {
        Assert.False(Clear("Harbor Lights", 2019, Movie("Harbor Lights", 2019), Movie("Harbor Lights", 2019)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("!!")]
    public void VeryShortOrEmptyTitles_AreNeverClear(string title)
    {
        Assert.False(Clear(title, null, Movie(title, null)));
    }

    [Fact]
    public void NoAnswers_IsNotClear()
    {
        Assert.False(Clear("Harbor Lights", 2019));
    }
}

public sealed class AutoMatchServiceTests
{
    private static MetadataCandidate Answer(string title, int? year, string id = "1") => new(id, title, year);

    private static AutoMatchService Service(ShowEnv env) => new(env.Matching, env.Service);

    [Fact]
    public async Task Movies_AClearAnswerIsMatched_AnUnclearOneIsLeft()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        env.AddFile(library, "Harbor Lights (2019).mkv");
        env.Provider.Candidates = [Answer("Harbor Lights", 2019, "10")];

        var first = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal(new AutoMatchResult(1, 0, null), first);
        var match = Assert.Single(env.MatchRows);
        Assert.Equal("10", match.ProviderId);

        var other = env.AddFile(library, "Copper Field.mkv");
        env.Provider.Candidates = [Answer("Copper Field", 1990, "20"), Answer("Copper Field", 2005, "21")];

        var second = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal(new AutoMatchResult(0, 1, null), second);
        Assert.DoesNotContain(env.MatchRows, m => m.MediaFileId == other.Id);
    }

    [Fact]
    public async Task Movies_AnExistingMatchIsNeverReplaced()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        var manual = MetadataMatch.Create(Guid.NewGuid(), file.Id, "tmdb", "99", MediaKind.Movie, "Chosen by hand", 2001, ShowEnv.Now, null);
        env.MatchRows.Add(manual);
        env.Provider.Candidates = [Answer("Harbor Lights", 2019, "10")];

        var result = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal(new AutoMatchResult(0, 0, null), result);
        Assert.Equal("99", Assert.Single(env.MatchRows).ProviderId);
        Assert.Equal(0, env.Provider.SearchCalls);
    }

    [Fact]
    public async Task Shows_OneClearAnswerMatchesTheWholeShow()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Harbor Show - S01E02.mkv");
        env.Provider.Candidates = [Answer("Harbor Show", 2018, "77")];

        var result = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal(new AutoMatchResult(1, 0, null), result);
        Assert.Equal("77", Assert.Single(env.ShowRows).ProviderId);
        Assert.Equal(1, env.Provider.SearchCalls);
    }

    [Fact]
    public async Task Shows_ARemakeWithTheSameTitleIsLeftForAPerson()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.Provider.Candidates = [Answer("Harbor Show", 2018, "77"), Answer("Harbor Show", 1990, "78")];

        var result = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal(new AutoMatchResult(0, 1, null), result);
        Assert.Empty(env.ShowRows);
    }

    [Fact]
    public async Task AProviderProblem_StopsTheRunWithASafeMessage()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        env.AddFile(library, "Harbor Lights (2019).mkv");
        env.AddFile(library, "Copper Field (1990).mkv");
        env.Provider.SearchThrows = new MetadataProviderException("No TMDB key is set. Add one in Settings.");

        var result = await Service(env).RunAsync(library, CancellationToken.None);

        Assert.Equal("No TMDB key is set. Add one in Settings.", result.Stopped);
        Assert.Equal(0, result.Matched);
        Assert.Equal(1, env.Provider.SearchCalls);
        Assert.Empty(env.MatchRows);
    }
}

public sealed class AutoMatchQueueTests
{
    [Fact]
    public void ALibraryIsQueuedOnce_UntilItsRunHasFinished()
    {
        var queue = new AutoMatchQueue(TimeProvider.System);
        var library = Guid.NewGuid();

        Assert.True(queue.Enqueue(library));
        Assert.False(queue.Enqueue(library));
        Assert.True(queue.StatusOf(library).Queued);

        queue.Begin(library);
        Assert.True(queue.StatusOf(library).Running);
        Assert.False(queue.Enqueue(library));

        queue.End(library, new AutoMatchResult(2, 1, null));
        var status = queue.StatusOf(library);
        Assert.False(status.Running);
        Assert.False(status.Queued);
        Assert.Equal(new AutoMatchResult(2, 1, null), status.Last);
        Assert.True(queue.Enqueue(library));
    }

    [Fact]
    public void StatusIsPerLibrary()
    {
        var queue = new AutoMatchQueue(TimeProvider.System);
        queue.Enqueue(Guid.NewGuid());

        var other = queue.StatusOf(Guid.NewGuid());

        Assert.False(other.Queued);
        Assert.Null(other.Last);
    }
}

public sealed class LocalMetadataFallbackTests
{
    private static readonly byte[] Picture = [1, 2, 3];

    [Fact]
    public async Task ListItems_UsesTheNfoTitleForAnUnmatchedMovie_ButNotOverACorrectionOrMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "hl.2019.1080p.mkv");
        env.LocalMeta.ByPath[file.Path] = new LocalMetadata("Harbor Lights", null, 2019, null, null, "55");

        var item = Assert.Single(await env.Matching.ListItemsAsync(library, CancellationToken.None));

        Assert.Equal("Harbor Lights", item.Title);
        Assert.Equal(2019, item.Year);
        Assert.Equal("55", item.LocalProviderId);
    }

    [Fact]
    public async Task AutoMatch_UsesTheTmdbIdFromTheNfoWithoutSearching()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "hl.mkv");
        env.LocalMeta.ByPath[file.Path] = new LocalMetadata("Harbor Lights", null, 2019, null, null, "55");
        env.Provider.Details = new MetadataCandidate("55", "Harbor Lights", 2019);

        var result = await new AutoMatchService(env.Matching, env.Service).RunAsync(library, CancellationToken.None);

        Assert.Equal(1, result.Matched);
        Assert.Equal(0, env.Provider.SearchCalls);
        Assert.Equal("55", Assert.Single(env.MatchRows).ProviderId);
    }

    [Fact]
    public async Task AutoMatch_FallsBackToSearchWhenTheProviderDoesNotKnowTheNfoId()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        env.LocalMeta.ByPath[file.Path] = new LocalMetadata("Harbor Lights", null, 2019, null, null, "55");
        env.Provider.Details = null;
        env.Provider.Candidates = [new MetadataCandidate("10", "Harbor Lights", 2019)];

        var result = await new AutoMatchService(env.Matching, env.Service).RunAsync(library, CancellationToken.None);

        Assert.Equal(1, result.Matched);
        Assert.Equal("10", Assert.Single(env.MatchRows).ProviderId);
    }

    [Fact]
    public async Task AutoMatch_ShowUsesTheTmdbIdFromTvshowNfo()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.LocalMeta.ByPath[file.Path] = new LocalMetadata("Harbor Show", null, 2018, null, null, "77");
        env.Provider.Details = new MetadataCandidate("77", "Harbor Show", 2018);

        var result = await new AutoMatchService(env.Matching, env.Service).RunAsync(library, CancellationToken.None);

        Assert.Equal(1, result.Matched);
        Assert.Equal(0, env.Provider.SearchCalls);
        Assert.Equal("77", Assert.Single(env.ShowRows).ProviderId);
    }

    [Fact]
    public async Task Confirm_FillsAMissingPosterFromALocalPicture_AndTheProviderPosterWins()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "Harbor Lights.mkv");
        env.LocalArt.Pictures[ArtworkKind.Poster] = Picture;
        env.Provider.Details = new MetadataCandidate("10", "Harbor Lights", 2019);

        await env.Matching.ConfirmAsync(file, library, new MetadataCandidate("10", "Harbor Lights", 2019), CancellationToken.None);

        var record = Assert.Single(env.ArtRows);
        Assert.Equal(ArtworkKind.Poster, record.Kind);

        // A second confirmation must not add another one for the same kind.
        await env.Matching.RefreshAsync(file, library, CancellationToken.None);
        Assert.Single(env.ArtRows);
    }

    [Fact]
    public async Task Confirm_ShowGetsAPictureFromTheShowFolder()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show", "Season 1", "Harbor Show - S01E01.mkv");
        env.LocalArt.Pictures[ArtworkKind.Backdrop] = Picture;
        var key = Assert.Single(await env.Service.ListShowsAsync(library, CancellationToken.None)).ShowKey;

        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("77", "Harbor Show", 2018), CancellationToken.None);

        Assert.Equal(ArtworkKind.Backdrop, Assert.Single(env.ArtRows).Kind);
    }
}
