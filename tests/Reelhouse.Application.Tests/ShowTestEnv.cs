using Reelhouse.Application.Artwork;
using Reelhouse.Application.Catalog;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Removal;
using Reelhouse.Application.Tests.Artwork;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Tests.Metadata;

internal sealed class FakeClock(DateTime utc) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
}

internal sealed class StubProvider : IMetadataProvider
{
    public IReadOnlyList<MetadataCandidate> Candidates { get; set; } = [];

    public Exception? SearchThrows { get; set; }

    public int SearchCalls { get; private set; }

    public MetadataCandidate? Details { get; set; }

    public int DetailsCalls { get; private set; }

    public bool LastDetailsBypassedCache { get; private set; }

    public MetadataKind? LastDetailsKind { get; private set; }

    public MetadataKind? LastSearchKind { get; private set; }

    public Dictionary<int, IReadOnlyList<EpisodeCandidate>> Seasons { get; } = [];

    public List<(int Season, bool Bypass)> SeasonCalls { get; } = [];

    public Task<IReadOnlyList<EpisodeCandidate>?> GetSeasonAsync(string showProviderId, int season, bool bypassCache, CancellationToken cancellationToken)
    {
        SeasonCalls.Add((season, bypassCache));
        return Task.FromResult(Seasons.TryGetValue(season, out var list) ? list : null);
    }

    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken)
    {
        LastSearchKind = kind;
        SearchCalls++;
        if (SearchThrows is not null)
        {
            throw SearchThrows;
        }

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

internal sealed class FakeLocalMetadata : ILocalMetadataSource
{
    public Dictionary<string, LocalMetadata> ByPath { get; } = [];

    public Task<LocalMetadata?> ReadMovieAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken) =>
        Task.FromResult(ByPath.TryGetValue(mediaPath, out var m) ? m : null);

    public Task<LocalMetadata?> ReadShowAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken) =>
        Task.FromResult(ByPath.TryGetValue(mediaPath, out var m) ? m : null);
}

internal sealed class FakeLocalArtwork : ILocalArtworkSource
{
    public Dictionary<ArtworkKind, byte[]> Pictures { get; } = [];

    public Task<byte[]?> ReadAsync(string libraryRoot, string mediaPath, ArtworkKind kind, bool isShow, CancellationToken cancellationToken) =>
        Task.FromResult(Pictures.TryGetValue(kind, out var b) ? b : null);
}

internal sealed class ShowEnv
{
    public FakeLocalMetadata LocalMeta { get; } = new();

    public FakeLocalArtwork LocalArt { get; } = new();

    private readonly List<MediaFile> _files = [];

    public StubProvider Provider { get; } = new();

    public List<ShowMatch> ShowRows { get; } = [];

    public List<MetadataOverride> CorrectionRows { get; } = [];

    public List<ArtworkRecord> ArtRows => _art.Rows;

    public ShowService Service { get; }

    public MatchService Matching { get; }

    public List<MetadataMatch> MatchRows { get; } = [];

    public ShowCatalogService Catalog { get; }

    public List<EpisodeInfo> EpisodeRows { get; } = [];

    public EpisodeInfoService Episodes { get; }

    public FakeImages Images { get; } = new();

    public FakeFolder StillFolder { get; } = new();

    public MediaRemovalService Removal { get; }

    public FakeRemover Remover { get; } = new();

    public List<Guid> RemovedRecordIds { get; } = [];

    public List<MediaLibrary> LibraryRows { get; } = [];

    public static readonly string Root = Path.Combine(Path.GetTempPath(), "reelhouse-tests", "shows");

    public static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeArtStore _art = new();

    public ShowEnv()
    {
        var clock = new FakeClock(Now);
        var artwork = new ArtworkService(Images, new FakeThumbs(), StillFolder, _art, clock);
        var items = new FakeItems(_files);
        var corrections = new FakeCorrections(CorrectionRows);
        var matching = new MatchService(Provider, new FakeMatchStore(MatchRows), corrections, items, artwork, clock, LocalMeta, LocalArt);
        Matching = matching;
        Service = new ShowService(Provider, matching, new FakeShows(ShowRows), corrections, items, artwork, clock, LocalMeta);
        var episodeStore = new FakeEpisodeStore(EpisodeRows);
        Catalog = new ShowCatalogService(new FakeLibraries(LibraryRows), Service, episodeStore);
        Episodes = new EpisodeInfoService(Provider, episodeStore, artwork, Service, clock);
        Removal = new MediaRemovalService(items, Remover, new FakeRemovalStore(_files, RemovedRecordIds), new FakeMatchStore(MatchRows), artwork, Service, Episodes);
    }

    public MediaLibrary AddLibrary(string name = "Shows", LibraryKind kind = LibraryKind.TvShows)
    {
        var library = MediaLibrary.Create(Guid.NewGuid(), name, kind, Root, Now);
        LibraryRows.Add(library);
        return library;
    }

    public MediaFile AddFile(MediaLibrary library, params string[] parts)
    {
        var path = Path.Combine(new[] { library.RootPath }.Concat(parts).ToArray());
        var file = MediaFile.Discover(Guid.NewGuid(), library.Id, path, 100, Now, Now);
        _files.Add(file);
        return file;
    }
}

internal sealed class FakeEpisodeStore(List<EpisodeInfo> rows) : IEpisodeInfoStore
{
    public Task<IReadOnlyList<EpisodeInfo>> ListAsync(Guid showMatchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EpisodeInfo>>(rows.Where(r => r.ShowMatchId == showMatchId).ToList());

    public Task<EpisodeInfo?> FindAsync(Guid showMatchId, int season, int episode, CancellationToken cancellationToken) =>
        Task.FromResult(rows.FirstOrDefault(r => r.ShowMatchId == showMatchId && r.Season == season && r.Episode == episode));

    public Task<EpisodeInfo?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(rows.FirstOrDefault(r => r.Id == id));

    public Task SaveAsync(EpisodeInfo info, CancellationToken cancellationToken)
    {
        if (!rows.Contains(info))
        {
            rows.Add(info);
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(IReadOnlyCollection<EpisodeInfo> infos, CancellationToken cancellationToken)
    {
        rows.RemoveAll(infos.Contains);
        return Task.CompletedTask;
    }
}

internal sealed class FakeRemover : IMediaFileRemover
{
    public List<string> Deleted { get; } = [];

    public HashSet<string> Locked { get; } = [];

    public FileRemoval Delete(string libraryRoot, string videoPath)
    {
        if (Locked.Contains(videoPath))
        {
            return FileRemoval.Failed("A file could not be deleted.");
        }

        Deleted.Add(videoPath);
        return new FileRemoval(true, false, 1, null);
    }
}

internal sealed class FakeRemovalStore(List<MediaFile> files, List<Guid> removed) : IMediaRemovalStore
{
    public Task RemoveRecordsAsync(IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken)
    {
        removed.AddRange(mediaFileIds);
        files.RemoveAll(f => mediaFileIds.Contains(f.Id));
        return Task.CompletedTask;
    }
}

internal sealed class FakeItems(List<MediaFile> files) : IMediaItemStore
{
    public Task<IReadOnlyList<MediaFile>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MediaFile>>(files.Where(f => f.LibraryId == libraryId && f.Status == FileStatus.Present).ToList());

    public Task<MediaFile?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        Task.FromResult(files.FirstOrDefault(f => f.Id == mediaFileId));
}

internal sealed class FakeMatchStore(List<MetadataMatch> rows) : IMetadataMatchStore
{
    public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        Task.FromResult(rows.FirstOrDefault(m => m.MediaFileId == mediaFileId));

    public Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MetadataMatch>>(rows.ToList());

    public Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken)
    {
        if (!rows.Contains(match))
        {
            rows.Add(match);
        }

        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        Task.FromResult(rows.RemoveAll(m => m.MediaFileId == mediaFileId) > 0);
}

internal sealed class EmptyMatches : IMetadataMatchStore
{
    public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) => Task.FromResult<MetadataMatch?>(null);

    public Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MetadataMatch>>([]);

    public Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken) => Task.FromResult(false);
}

internal sealed class FakeCorrections(List<MetadataOverride> rows) : IMetadataOverrideStore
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

internal sealed class FakeShows(List<ShowMatch> rows) : IShowMatchStore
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

internal sealed class FakeLibraries(List<MediaLibrary> rows) : Reelhouse.Application.Libraries.ILibraryRepository
{
    public Task<IReadOnlyList<MediaLibrary>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MediaLibrary>>(rows.ToList());

    public Task AddAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        rows.Add(library);
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(rows.RemoveAll(l => l.Id == id) > 0);
}
