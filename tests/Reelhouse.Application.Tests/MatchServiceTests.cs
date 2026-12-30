using Reelhouse.Application.Artwork;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Tests.Artwork;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class MatchServiceTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "reelhouse-tests", "movies");
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ListItems_ShowsFilenameTitle_AndNeverCallsTheProvider()
    {
        var env = new Env();
        var library = env.AddLibrary();
        env.AddFile(library, "Harbor Lights (2019).mkv");

        var items = await env.Service.ListItemsAsync(library, CancellationToken.None);

        var item = Assert.Single(items);
        Assert.Equal("Harbor Lights", item.Title);
        Assert.Equal(2019, item.Year);
        Assert.Null(item.Match);
        Assert.False(item.Corrected);
        Assert.Equal(0, env.Provider.SearchCalls);
    }

    [Fact]
    public async Task Confirm_StoresTheCandidate_AndItWinsOverTheFilename()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");

        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Harbor Lights: The Film", 2020), CancellationToken.None);

        var item = Assert.Single(await env.Service.ListItemsAsync(library, CancellationToken.None));
        Assert.NotNull(item.Match);
        Assert.Equal("Harbor Lights: The Film", item.Title);
        Assert.Equal(2020, item.Year);
    }

    [Fact]
    public async Task Confirm_FromASearchResult_AsksForRatingAndCollection()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        env.Provider.Details = new MetadataCandidate("55", "Harbor Lights", 2019, Rating: 7.5, CollectionId: "9", CollectionName: "Harbor Collection");

        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Harbor Lights", 2019), CancellationToken.None);

        var match = await env.Matches.FindAsync(file.Id, CancellationToken.None);
        Assert.NotNull(match);
        Assert.Equal(7.5, match.VoteAverage);
        Assert.Equal("Harbor Collection", match.CollectionName);
        Assert.False(env.Provider.LastDetailsBypassedCache);
    }

    [Fact]
    public async Task Confirm_WhenTheCachedDetailsHaveNoRating_AsksTheProviderAgain()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        env.Provider.Details = new MetadataCandidate("55", "Harbor Lights", 2019);

        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Harbor Lights", 2019), CancellationToken.None);

        Assert.Equal(2, env.Provider.DetailsCalls);
        Assert.True(env.Provider.LastDetailsBypassedCache);
    }

    [Fact]
    public async Task Correction_WinsOverTheConfirmedMatch()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Matched Title", 2020), CancellationToken.None);

        await env.Service.SaveCorrectionAsync(file.Id, "Hand Typed", null, null, null, CancellationToken.None);

        var item = Assert.Single(await env.Service.ListItemsAsync(library, CancellationToken.None));
        Assert.Equal("Hand Typed", item.Title);
        Assert.True(item.Corrected);
    }

    [Fact]
    public async Task Confirm_TwiceReplacesTheMatch()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");

        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("1", "First", 2001), CancellationToken.None);
        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("2", "Second", 2002), CancellationToken.None);

        var match = await env.Matches.FindAsync(file.Id, CancellationToken.None);
        Assert.NotNull(match);
        Assert.Equal("2", match!.ProviderId);
        Assert.Equal("Second", match.Title);
        Assert.Single(env.MatchRows);
    }

    [Fact]
    public async Task Refresh_BypassesTheCacheAndUpdatesTheTitle()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Old Title", 2020), CancellationToken.None);
        env.Provider.Details = new MetadataCandidate("55", "New Title", 2021);

        var refreshed = await env.Service.RefreshAsync(file, library, CancellationToken.None);

        Assert.True(refreshed.Changed);
        Assert.True(env.Provider.LastDetailsBypassedCache);
        Assert.Equal("New Title", (await env.Matches.FindAsync(file.Id, CancellationToken.None))!.Title);
    }

    [Fact]
    public async Task Refresh_WithoutAMatch_ReturnsFalse()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");

        Assert.False((await env.Service.RefreshAsync(file, library, CancellationToken.None)).Changed);
        Assert.Equal(0, env.Provider.DetailsCalls);
    }

    [Fact]
    public async Task Refresh_WhenTheProviderDropsTheTitle_KeepsTheMatch()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Kept Title", 2020), CancellationToken.None);
        env.Provider.Details = null;

        await Assert.ThrowsAsync<MetadataProviderException>(() => env.Service.RefreshAsync(file, library, CancellationToken.None));

        Assert.Equal("Kept Title", (await env.Matches.FindAsync(file.Id, CancellationToken.None))!.Title);
    }

    [Fact]
    public async Task Unmatch_RemovesTheMatch()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Service.ConfirmAsync(file, library, new MetadataCandidate("55", "Title", 2020), CancellationToken.None);

        Assert.True(await env.Service.UnmatchAsync(file.Id, CancellationToken.None));

        Assert.Empty(env.MatchRows);
    }

    [Fact]
    public async Task EmptyCorrection_RemovesTheCorrection()
    {
        var env = new Env();
        var library = env.AddLibrary();
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        await env.Service.SaveCorrectionAsync(file.Id, "Typed", null, null, null, CancellationToken.None);

        await env.Service.SaveCorrectionAsync(file.Id, " ", null, null, null, CancellationToken.None);

        Assert.Empty(env.CorrectionRows);
    }

    private sealed class FakeClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    private sealed class FakeProvider : IMetadataProvider
    {
        public int SearchCalls { get; private set; }

        public int DetailsCalls { get; private set; }

        public bool LastDetailsBypassedCache { get; private set; }

        public MetadataCandidate? Details { get; set; }

        public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken)
        {
            SearchCalls++;
            return Task.FromResult<IReadOnlyList<MetadataCandidate>>(Array.Empty<MetadataCandidate>());
        }

        public Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken)
        {
            DetailsCalls++;
            LastDetailsBypassedCache = bypassCache;
            return Task.FromResult(Details);
        }
    }

    private sealed class Env
    {
        public FakeProvider Provider { get; } = new();

        public List<MetadataMatch> MatchRows { get; } = new();

        public List<MetadataOverride> CorrectionRows { get; } = new();

        private readonly List<MediaFile> _files = new();

        public FakeMatches Matches { get; }

        public FakeCorrections Corrections { get; }

        public MatchService Service { get; }

        public Env()
        {
            Matches = new FakeMatches(MatchRows, _files);
            Corrections = new FakeCorrections(CorrectionRows, _files);
            var clock = new FakeClock(Now);
            var artwork = new ArtworkService(new FakeImages(), new FakeThumbs(), new FakeFolder(), new FakeArtStore(), clock);
            Service = new MatchService(Provider, Matches, Corrections, new FakeItems(_files), artwork, clock);
        }

        public MediaLibrary AddLibrary() =>
            MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, Root, Now);

        public MediaFile AddFile(MediaLibrary library, string fileName)
        {
            var file = MediaFile.Discover(Guid.NewGuid(), library.Id, Path.Combine(library.RootPath, fileName), 100, Now, Now);
            _files.Add(file);
            return file;
        }
    }

    private sealed class FakeItems(List<MediaFile> files) : IMediaItemStore
    {
        public Task<IReadOnlyList<MediaFile>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaFile>>(files.Where(f => f.LibraryId == libraryId).ToList());

        public Task<MediaFile?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(files.FirstOrDefault(f => f.Id == mediaFileId));
    }

    private sealed class FakeMatches(List<MetadataMatch> rows, List<MediaFile> files) : IMetadataMatchStore
    {
        public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(m => m.MediaFileId == mediaFileId));

        public Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MetadataMatch>>(rows.Where(m => files.Any(f => f.Id == m.MediaFileId && f.LibraryId == libraryId)).ToList());

        public Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken)
        {
            if (!rows.Contains(match))
            {
                rows.Add(match);
            }

            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken)
        {
            var removed = rows.RemoveAll(m => m.MediaFileId == mediaFileId) > 0;
            return Task.FromResult(removed);
        }
    }

    private sealed class FakeCorrections(List<MetadataOverride> rows, List<MediaFile> files) : IMetadataOverrideStore
    {
        public Task<MetadataOverride?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(o => o.MediaFileId == mediaFileId));

        public Task<IReadOnlyList<MetadataOverride>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MetadataOverride>>(rows.Where(o => files.Any(f => f.Id == o.MediaFileId && f.LibraryId == libraryId)).ToList());

        public Task SaveAsync(MetadataOverride metadataOverride, CancellationToken cancellationToken)
        {
            if (!rows.Contains(metadataOverride))
            {
                rows.Add(metadataOverride);
            }

            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken)
        {
            var removed = rows.RemoveAll(o => o.MediaFileId == mediaFileId) > 0;
            return Task.FromResult(removed);
        }
    }
}
