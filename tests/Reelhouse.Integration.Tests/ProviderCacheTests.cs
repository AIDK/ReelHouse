using Reelhouse.Application.Metadata;
using Reelhouse.Infrastructure.Metadata;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class ProviderCacheTests
{
    private static readonly DateTime Start = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Search_IsServedFromCache_OnRepeat()
    {
        var clock = new MovableClock(Start);
        var inner = new CountingProvider();
        var provider = new CachingMetadataProvider(inner, new ProviderResponseCache(clock));

        await provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", 2019, CancellationToken.None);
        var again = await provider.SearchAsync(MetadataKind.Movie, "  harbor lights ", 2019, CancellationToken.None);

        Assert.Equal(1, inner.SearchCalls);
        Assert.Single(again);
    }

    [Fact]
    public async Task Search_IsCalledAgain_AfterTheLifetimeEnds()
    {
        var clock = new MovableClock(Start);
        var inner = new CountingProvider();
        var provider = new CachingMetadataProvider(inner, new ProviderResponseCache(clock));

        await provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", null, CancellationToken.None);
        clock.Now = Start.Add(CachingMetadataProvider.SearchLifetime).AddMinutes(1);
        await provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", null, CancellationToken.None);

        Assert.Equal(2, inner.SearchCalls);
    }

    [Fact]
    public async Task Details_BypassCache_CallsTheProviderAgain()
    {
        var clock = new MovableClock(Start);
        var inner = new CountingProvider();
        var provider = new CachingMetadataProvider(inner, new ProviderResponseCache(clock));

        await provider.GetDetailsAsync(MetadataKind.Movie, "55", bypassCache: false, CancellationToken.None);
        await provider.GetDetailsAsync(MetadataKind.Movie, "55", bypassCache: false, CancellationToken.None);
        await provider.GetDetailsAsync(MetadataKind.Movie, "55", bypassCache: true, CancellationToken.None);

        Assert.Equal(2, inner.DetailsCalls);
    }

    [Fact]
    public async Task FailedCalls_AreNotCached()
    {
        var clock = new MovableClock(Start);
        var inner = new CountingProvider { FailNextSearch = true };
        var provider = new CachingMetadataProvider(inner, new ProviderResponseCache(clock));

        await Assert.ThrowsAsync<MetadataProviderException>(() =>
            provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", null, CancellationToken.None));
        await provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", null, CancellationToken.None);

        Assert.Equal(2, inner.SearchCalls);
    }

    [Fact]
    public async Task Details_RejectsNonNumericIds_BeforeAnyRequest()
    {
        var provider = new TmdbMetadataProvider(new HttpClient(), new NoKey());

        await Assert.ThrowsAsync<MetadataProviderException>(() =>
            provider.GetDetailsAsync(MetadataKind.Movie, "../account", bypassCache: false, CancellationToken.None));
    }

    private sealed class MovableClock(DateTime utc) : TimeProvider
    {
        public DateTime Now { get; set; } = utc;

        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class NoKey : IMetadataApiKeyReader
    {
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class CountingProvider : IMetadataProvider
    {
        public int SearchCalls { get; private set; }

        public int DetailsCalls { get; private set; }

        public bool FailNextSearch { get; set; }

        public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken)
        {
            SearchCalls++;
            if (FailNextSearch)
            {
                FailNextSearch = false;
                throw new MetadataProviderException("TMDB could not be reached.");
            }

            IReadOnlyList<MetadataCandidate> results = new[] { new MetadataCandidate("55", title, year) };
            return Task.FromResult(results);
        }

        public Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken)
        {
            DetailsCalls++;
            return Task.FromResult<MetadataCandidate?>(new MetadataCandidate(providerId, "Title", 2020));
        }
    }
}
