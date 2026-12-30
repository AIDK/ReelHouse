using Reelhouse.Application.Artwork;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Tests.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Artwork;

public sealed class ArtworkRefreshServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Run_FillsRatingAndCollection_SkippingTheCacheOnlyForMoviesWithoutThem()
    {
        var unrated = MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "1", MediaKind.Movie, "Delta Run", 1984, Now);
        var rated = MetadataMatch.Create(Guid.NewGuid(), Guid.NewGuid(), "tmdb", "2", MediaKind.Movie, "Delta Run Two", 1987, Now);
        rated.SetRatingAndCollection(6, null, null);
        var provider = new DetailsProvider();
        var service = new ArtworkRefreshService(
            new OneLibrary(),
            new FakeMatchStore([unrated, rated]),
            new FakeShows([]),
            provider,
            new ArtworkService(new FakeImages(), new FakeThumbs(), new FakeFolder(), new FakeArtStore(), new FakeClock(Now)));

        await service.RunAsync(_ => { }, CancellationToken.None);

        Assert.Equal(7.5, unrated.VoteAverage);
        Assert.Equal("Delta Collection", unrated.CollectionName);
        Assert.Equal(new[] { ("1", true), ("2", false) }, provider.Calls);
    }

    private sealed class DetailsProvider : IMetadataProvider
    {
        public List<(string Id, bool BypassCache)> Calls { get; } = new();

        public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken)
        {
            Calls.Add((providerId, bypassCache));
            return Task.FromResult<MetadataCandidate?>(new MetadataCandidate(providerId, "Delta", 1984, Rating: 7.5, CollectionId: "9", CollectionName: "Delta Collection"));
        }
    }

    private sealed class OneLibrary : ILibraryRepository
    {
        public Task<IReadOnlyList<MediaLibrary>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MediaLibrary>>(new[] { MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, Path.GetTempPath(), Now) });

        public Task AddAsync(MediaLibrary library, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
