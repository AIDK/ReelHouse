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
        var env = new Env();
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
        var env = new Env();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "Harbor Show - S01E02.mkv").MarkMissing();

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        Assert.Equal(1, Assert.Single(shows).EpisodeCount);
    }

    [Fact]
    public async Task ListShows_SpellingsOfTheSameTitleShareOneGroup()
    {
        var env = new Env();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        env.AddFile(library, "harbor.show.S01E02.mkv");

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        Assert.Equal(2, Assert.Single(shows).EpisodeCount);
    }

    [Fact]
    public async Task ListShows_ACorrectionMovesAFileToAnotherShow()
    {
        var env = new Env();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Show - S01E01.mkv");
        var odd = env.AddFile(library, "Strange Name - S01E02.mkv");
        env.CorrectionRows.Add(MetadataOverride.Create(Guid.NewGuid(), odd.Id, "Harbor Show", null, null, null, Now));

        var shows = await env.Service.ListShowsAsync(library, CancellationToken.None);

        var show = Assert.Single(shows);
        Assert.Equal(2, show.EpisodeCount);
    }

    [Fact]
    public async Task Confirm_StoresOneMatchForTheWholeShow_WithItsOverview()
    {
        var env = new Env();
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
        var env = new Env();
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
        var env = new Env();
        var movies = MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, Root, Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Service.ConfirmAsync(movies, "key", new MetadataCandidate("1", "Title", 2000), CancellationToken.None));
    }

    [Fact]
    public async Task Confirm_FetchesArtworkForTheShowMatch()
    {
        var env = new Env();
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
        var env = new Env();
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
        var env = new Env();
        var library = env.AddLibrary();

        var result = await env.Service.RefreshAsync(library, "harbor show", CancellationToken.None);

        Assert.False(result.Changed);
        Assert.Equal(0, env.Provider.DetailsCalls);
    }

    [Fact]
    public async Task Refresh_WhenTheProviderDropsTheShow_KeepsTheMatch()
    {
        var env = new Env();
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
        var env = new Env();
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
        var env = new Env();
        var library = env.AddLibrary();
        env.Provider.Candidates = [new MetadataCandidate("77", "Harbor Show", 2018), new MetadataCandidate("78", "Other", 2000)];

        var ranked = await env.Service.SearchAsync(library, "Harbor Show", 2018, CancellationToken.None);

        Assert.Equal(MetadataKind.TvShow, env.Provider.LastSearchKind);
        Assert.Equal("77", ranked[0].Candidate.ProviderId);
        Assert.True(ranked[0].IsBestMatch);
    }

    private sealed class FakeClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    private sealed class StubProvider : IMetadataProvider
    {
        public IReadOnlyList<MetadataCandidate> Candidates { get; set; } = [];

        public MetadataCandidate? Details { get; set; }

        public int DetailsCalls { get; private set; }

        public bool LastDetailsBypassedCache { get; private set; }

        public MetadataKind? LastDetailsKind { get; private set; }

        public MetadataKind? LastSearchKind { get; private set; }

        public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken)
        {
            LastSearchKind = kind;
            return Task.FromResult(Candidates);
        }

        public Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken)
        {
            DetailsCalls++;
            LastDetailsKind = kind;
            LastDetailsBypassedCache = bypassCache;
            return Task.FromResult(Details);
        }
    }

    private sealed class Env
    {
        private readonly List<MediaFile> _files = [];

        public StubProvider Provider { get; } = new();

        public List<ShowMatch> ShowRows { get; } = [];

        public List<MetadataOverride> CorrectionRows { get; } = [];

        public List<ArtworkRecord> ArtRows => _art.Rows;

        public ShowService Service { get; }

        private readonly FakeArtStore _art = new();

        public Env()
        {
            var clock = new FakeClock(Now);
            var artwork = new ArtworkService(new FakeImages(), new FakeThumbs(), new FakeFolder(), _art, clock);
            var items = new FakeItems(_files);
            var corrections = new FakeCorrections(CorrectionRows);
            var matching = new MatchService(Provider, new EmptyMatches(), corrections, items, artwork, clock);
            Service = new ShowService(Provider, matching, new FakeShows(ShowRows), corrections, items, artwork, clock);
        }

        public MediaLibrary AddLibrary() =>
            MediaLibrary.Create(Guid.NewGuid(), "Shows", LibraryKind.TvShows, Root, Now);

        public MediaFile AddFile(MediaLibrary library, params string[] parts)
        {
            var path = Path.Combine(new[] { library.RootPath }.Concat(parts).ToArray());
            var file = MediaFile.Discover(Guid.NewGuid(), library.Id, path, 100, Now, Now);
            _files.Add(file);
            return file;
        }
    }

    private sealed class FakeItems(List<MediaFile> files) : IMediaItemStore
    {
        public Task<IReadOnlyList<MediaFile>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaFile>>(files.Where(f => f.LibraryId == libraryId && f.Status == FileStatus.Present).ToList());

        public Task<MediaFile?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(files.FirstOrDefault(f => f.Id == mediaFileId));
    }

    private sealed class EmptyMatches : IMetadataMatchStore
    {
        public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) => Task.FromResult<MetadataMatch?>(null);

        public Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MetadataMatch>>([]);

        public Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeCorrections(List<MetadataOverride> rows) : IMetadataOverrideStore
    {
        public Task<MetadataOverride?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(o => o.MediaFileId == mediaFileId));

        public Task<IReadOnlyList<MetadataOverride>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MetadataOverride>>(rows.ToList());

        public Task SaveAsync(MetadataOverride metadataOverride, CancellationToken cancellationToken)
        {
            if (!rows.Contains(metadataOverride))
            {
                rows.Add(metadataOverride);
            }

            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.RemoveAll(o => o.MediaFileId == mediaFileId) > 0);
    }

    private sealed class FakeShows(List<ShowMatch> rows) : IShowMatchStore
    {
        public Task<IReadOnlyList<ShowMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShowMatch>>(rows.Where(m => m.LibraryId == libraryId).ToList());

        public Task<ShowMatch?> FindAsync(Guid libraryId, string showKey, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(m => m.LibraryId == libraryId && m.ShowKey == showKey));

        public Task SaveAsync(ShowMatch match, CancellationToken cancellationToken)
        {
            if (!rows.Contains(match))
            {
                rows.Add(match);
            }

            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(Guid showMatchId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.RemoveAll(m => m.Id == showMatchId) > 0);
    }
}
