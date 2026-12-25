using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>
/// Starts the real app (background services, SQLite, dependency injection) with a stand-in for TMDB and checks
/// that a queued automatic run matches the clear title and leaves the unclear one alone.
/// </summary>
public sealed class AutoMatchEndToEndTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dataFolder))
            {
                Directory.Delete(_dataFolder, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private sealed class StandInProvider : IMetadataProvider
    {
        public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken)
        {
            IReadOnlyList<MetadataCandidate> answers = title.Contains("Harbor", StringComparison.OrdinalIgnoreCase)
                ? [new MetadataCandidate("501", "Harbor Lights", 2019)]
                : [new MetadataCandidate("601", "Copper Field", 1990), new MetadataCandidate("602", "Copper Field", 2005)];
            return Task.FromResult(answers);
        }

        public Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken) =>
            Task.FromResult<MetadataCandidate?>(null);
    }

    [Fact]
    public async Task AQueuedRun_MatchesTheClearTitle_AndLeavesTheUnclearOne()
    {
        await using var baseFactory = new ReelhouseWebFactory(_dataFolder);
        await using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMetadataProvider>();
            services.AddScoped<IMetadataProvider, StandInProvider>();
        }));

        var now = DateTime.UtcNow;
        var root = Path.Combine(_dataFolder, "media-root");
        Directory.CreateDirectory(root);
        var library = MediaLibrary.Create(Guid.NewGuid(), "Movies", LibraryKind.Movies, root, now);
        var clear = MediaFile.Discover(Guid.NewGuid(), library.Id, Path.Combine(root, "Harbor Lights (2019).mkv"), 10, now, now);
        var unclear = MediaFile.Discover(Guid.NewGuid(), library.Id, Path.Combine(root, "Copper Field.mkv"), 10, now, now);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ReelhouseDbContext>();
            db.MediaLibraries.Add(library);
            db.MediaFiles.AddRange(clear, unclear);
            await db.SaveChangesAsync();
        }

        var queue = factory.Services.GetRequiredService<AutoMatchQueue>();
        Assert.True(queue.Enqueue(library.Id));

        AutoMatchStatus status;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        do
        {
            await Task.Delay(100);
            status = queue.StatusOf(library.Id);
        }
        while (status.Last is null && DateTime.UtcNow < deadline);

        Assert.NotNull(status.Last);
        Assert.Null(status.Last!.Stopped);
        Assert.Equal(1, status.Last.Matched);
        Assert.Equal(1, status.Last.NeedLook);

        using var check = factory.Services.CreateScope();
        var matches = await check.ServiceProvider.GetRequiredService<ReelhouseDbContext>().MetadataMatches.AsNoTracking().ToListAsync();
        var match = Assert.Single(matches);
        Assert.Equal(clear.Id, match.MediaFileId);
        Assert.Equal("501", match.ProviderId);
    }
}
