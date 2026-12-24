using System.Net;
using System.Net.Http.Headers;
using Reelhouse.Application.Metadata;
using Reelhouse.Infrastructure.Metadata;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class TmdbProviderTests
{
    private const string Token = "test-read-token-0123456789";

    private sealed class FixedKey(string? key) : IMetadataApiKeyReader
    {
        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(key);
    }

    private sealed class CannedHandler(HttpStatusCode status, string body, Action<HttpRequestMessage>? capture = null)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            capture?.Invoke(request);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    private static HttpClient ClientFor(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://api.themoviedb.org/3/") };

    [Fact]
    public async Task SearchSendsTokenInHeaderNotUrl()
    {
        HttpRequestMessage? seen = null;
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "{\"results\":[]}", r => seen = r));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        await provider.SearchAsync(MetadataKind.Movie, "Harbor Lights", 2026, CancellationToken.None);

        Assert.NotNull(seen);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", Token), seen.Headers.Authorization);
        Assert.DoesNotContain(Token, seen.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("query=Harbor%20Lights", seen.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("year=2026", seen.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResultsAreReadWithYears()
    {
        const string body = "{\"results\":[{\"id\":603,\"title\":\"The Matrix\",\"release_date\":\"1999-03-30\"},{\"id\":5,\"title\":\"No Date\"}]}";
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, body));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        var results = await provider.SearchAsync(MetadataKind.Movie, "matrix", null, CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal(new MetadataCandidate("603", "The Matrix", 1999), results[0]);
        Assert.Equal(new MetadataCandidate("5", "No Date", null), results[1]);
    }

    [Fact]
    public async Task MissingKeyFailsBeforeAnyRequest()
    {
        var called = false;
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "{}", _ => called = true));
        var provider = new TmdbMetadataProvider(client, new FixedKey(null));

        var error = await Assert.ThrowsAsync<MetadataProviderException>(() =>
            provider.SearchAsync(MetadataKind.Movie, "x", null, CancellationToken.None));

        Assert.Contains("No TMDB key", error.Message, StringComparison.Ordinal);
        Assert.False(called);
    }

    [Fact]
    public async Task ErrorStatusGivesSafeMessageWithoutKey()
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.Unauthorized, "{\"status_message\":\"bad\"}"));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        var error = await Assert.ThrowsAsync<MetadataProviderException>(() =>
            provider.SearchAsync(MetadataKind.TvShow, "Quiet Harbor", null, CancellationToken.None));

        Assert.Contains("401", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BadJsonGivesSafeMessage()
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "not json"));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        await Assert.ThrowsAsync<MetadataProviderException>(() =>
            provider.SearchAsync(MetadataKind.Movie, "x", null, CancellationToken.None));
    }
}
