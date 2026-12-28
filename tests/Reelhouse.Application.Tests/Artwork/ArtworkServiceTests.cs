using Reelhouse.Application.Artwork;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Artwork;

public sealed class ArtworkServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Fetch_StoresAThumbnailForPosterAndBackdrop()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();

        var warning = await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", "/back1.jpg", CancellationToken.None);

        Assert.Null(warning);
        Assert.Equal(2, env.Store.Rows.Count);
        Assert.Equal(2, env.Images.Downloads);
        Assert.All(env.Store.Rows, r => Assert.True(ArtworkRecord.IsValidFileName(r.FileName)));
        Assert.Contains(env.Folder.Files.Keys, k => k == env.Store.Rows.First(r => r.Kind == ArtworkKind.Poster).FileName);
    }

    [Fact]
    public async Task Fallback_IsDrawnOnceThenReadFromTheFolder()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();

        var first = await env.Service.GetFallbackAsync(matchId, ArtworkKind.Backdrop, CancellationToken.None);
        var key = Assert.Single(env.Folder.Files.Keys);
        env.Folder.Files[key] = new byte[] { 7 };
        var second = await env.Service.GetFallbackAsync(matchId, ArtworkKind.Backdrop, CancellationToken.None);

        Assert.True(FallbackArtwork.IsValidFileName(key));
        Assert.NotEmpty(first);
        Assert.Equal(new byte[] { 7 }, second);
        Assert.Empty(env.Store.Rows);
    }

    [Fact]
    public async Task Fetch_WithTheSamePicture_DoesNotDownloadAgain()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();
        await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", null, CancellationToken.None);

        await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", null, CancellationToken.None);

        Assert.Equal(1, env.Images.Downloads);
    }

    [Fact]
    public async Task Fetch_OfAPictureStoredAtAnOlderSize_DownloadsItAgain()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();
        await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", null, CancellationToken.None);
        var stored = env.Store.Rows.Single();
        // Simulate a record made before pictures were stored sharper: its hash was just the path's.
        env.Store.Rows[0] = ArtworkRecord.Create(stored.Id, matchId, ArtworkKind.Poster, stored.FileName, ArtworkPaths.Sha256Hex("/poster1.jpg"), DateTime.UtcNow);

        await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", null, CancellationToken.None);

        Assert.Equal(2, env.Images.Downloads);
        Assert.Single(env.Store.Rows);
        Assert.Equal(ArtworkPaths.SourceHash("/poster1.jpg", ArtworkPaths.PosterSize), env.Store.Rows.Single().SourceHash);
    }

    [Fact]
    public async Task Fetch_OfABackdropStoredAt1280_DownloadsTheOriginalSize()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();
        await env.Service.FetchForMatchAsync(matchId, null, "/back1.jpg", CancellationToken.None);
        var stored = env.Store.Rows.Single();
        env.Store.Rows[0] = ArtworkRecord.Create(stored.Id, matchId, ArtworkKind.Backdrop, stored.FileName, ArtworkPaths.SourceHash("/back1.jpg", "w1280"), DateTime.UtcNow);

        await env.Service.FetchForMatchAsync(matchId, null, "/back1.jpg", CancellationToken.None);

        Assert.Equal(2, env.Images.Downloads);
        Assert.Equal(ArtworkPaths.SourceHash("/back1.jpg", "original"), env.Store.Rows.Single().SourceHash);
    }

    [Fact]
    public async Task Fetch_WithAChangedPicture_ReplacesTheOldFile()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();
        await env.Service.FetchForMatchAsync(matchId, "/old1.jpg", null, CancellationToken.None);
        var oldFile = env.Store.Rows.Single().FileName;

        await env.Service.FetchForMatchAsync(matchId, "/new1.jpg", null, CancellationToken.None);

        Assert.Single(env.Store.Rows);
        Assert.NotEqual(oldFile, env.Store.Rows.Single().FileName);
        Assert.False(env.Folder.Files.ContainsKey(oldFile));
    }

    [Fact]
    public async Task InvalidPath_IsRefusedBeforeAnyRequest()
    {
        var env = new Env();

        var warning = await env.Service.FetchForMatchAsync(Guid.NewGuid(), "/../secret.jpg", "/a/b.jpg", CancellationToken.None);

        Assert.Null(warning);
        Assert.Equal(0, env.Images.Downloads);
        Assert.Empty(env.Store.Rows);
    }

    [Fact]
    public async Task ProviderProblem_BecomesAWarning_AndKeepsNoRecord()
    {
        var env = new Env();
        env.Images.Respond = (_, _) => throw new ArtworkException("TMDB pictures could not be reached.");

        var warning = await env.Service.FetchForMatchAsync(Guid.NewGuid(), "/poster1.jpg", null, CancellationToken.None);

        Assert.Equal("TMDB pictures could not be reached.", warning);
        Assert.Empty(env.Store.Rows);
    }

    [Fact]
    public async Task MissingPicture_BecomesAWarning()
    {
        var env = new Env();
        env.Images.Respond = (_, _) => null;

        var warning = await env.Service.FetchForMatchAsync(Guid.NewGuid(), "/gone1.jpg", null, CancellationToken.None);

        Assert.NotNull(warning);
        Assert.Empty(env.Store.Rows);
    }

    [Fact]
    public async Task CandidatePoster_IsCachedByPath()
    {
        var env = new Env();

        await env.Service.GetCandidatePosterAsync("/cand1.jpg", CancellationToken.None);
        var second = await env.Service.GetCandidatePosterAsync("/cand1.jpg", CancellationToken.None);

        Assert.NotNull(second);
        Assert.Equal(1, env.Images.Downloads);
    }

    [Fact]
    public async Task CandidatePoster_WithAnInvalidPath_ReturnsNothing()
    {
        var env = new Env();

        Assert.Null(await env.Service.GetCandidatePosterAsync("../etc/passwd", CancellationToken.None));
        Assert.Equal(0, env.Images.Downloads);
    }

    [Fact]
    public async Task RemoveForMatch_DeletesFilesAndRecords()
    {
        var env = new Env();
        var matchId = Guid.NewGuid();
        await env.Service.FetchForMatchAsync(matchId, "/poster1.jpg", "/back1.jpg", CancellationToken.None);

        await env.Service.RemoveForMatchAsync(matchId, CancellationToken.None);

        Assert.Empty(env.Store.Rows);
        Assert.Empty(env.Folder.Files);
    }

    [Theory]
    [InlineData("/abc123.jpg", true)]
    [InlineData("/abc123.png", true)]
    [InlineData("/../abc.jpg", false)]
    [InlineData("/a/b.jpg", false)]
    [InlineData("/abc.gif", false)]
    [InlineData("abc.jpg", false)]
    [InlineData(null, false)]
    public void ProviderPaths_AreCheckedStrictly(string? path, bool expected) =>
        Assert.Equal(expected, ArtworkPaths.IsValidProviderPath(path));

    [Fact]
    public void ArtworkFileNames_MatchTheRecordPattern()
    {
        Assert.True(ArtworkRecord.IsValidFileName(Guid.NewGuid().ToString("N") + ".jpg"));
        Assert.False(ArtworkRecord.IsValidFileName("..\\secret.jpg"));
        Assert.Equal(36, ArtworkPaths.CandidateFileName("/cand1.jpg").Length);
    }

    private sealed class FakeClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class Env
    {
        public FakeImages Images { get; } = new();

        public FakeFolder Folder { get; } = new();

        public FakeArtStore Store { get; } = new();

        public ArtworkService Service { get; }

        public Env()
        {
            Service = new ArtworkService(Images, new FakeThumbs(), Folder, Store, new FakeClock());
        }
    }
}
