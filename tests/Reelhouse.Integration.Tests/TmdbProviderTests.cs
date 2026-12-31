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

    [Theory]
    [InlineData("\"vote_average\":7.8,\"belongs_to_collection\":{\"id\":9,\"name\":\"Delta Collection\"}", 7.8, "9", "Delta Collection")]
    [InlineData("\"vote_average\":6,\"belongs_to_collection\":null", 6, null, null)]
    [InlineData("\"runtime\":90", 0, null, null)]
    public async Task DetailsCarryRatingAndCollection(string extra, double rating, string? collectionId, string? collectionName)
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "{\"title\":\"Delta Run\"," + extra + "}"));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        var details = await provider.GetDetailsAsync(MetadataKind.Movie, "100", bypassCache: false, CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal(rating, details.Rating);
        Assert.Equal(collectionId, details.CollectionId);
        Assert.Equal(collectionName, details.CollectionName);
    }

    [Theory]
    [InlineData("\"status\":\"Returning Series\"", Reelhouse.Domain.Metadata.ShowStatus.Continuing)]
    [InlineData("\"status\":\"Canceled\"", Reelhouse.Domain.Metadata.ShowStatus.Ended)]
    [InlineData("\"status\":\"Ended\"", Reelhouse.Domain.Metadata.ShowStatus.Ended)]
    public async Task ShowDetailsCarryStatus(string extra, Reelhouse.Domain.Metadata.ShowStatus expected)
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "{\"name\":\"Harbor Show\"," + extra + "}"));
        var provider = new TmdbMetadataProvider(client, new FixedKey("key"));

        var details = await provider.GetDetailsAsync(MetadataKind.TvShow, "5", false, CancellationToken.None);

        Assert.Equal(expected, details!.Status);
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

    [Fact]
    public async Task SeasonEpisodesAreRead_AndBadFieldsAreDropped()
    {
        HttpRequestMessage? seen = null;
        const string body = "{\"episodes\":[" +
            "{\"episode_number\":1,\"name\":\"Arrival\",\"overview\":\"A boat.\",\"air_date\":\"2018-01-05\",\"still_path\":\"/a.jpg\"}," +
            "{\"episode_number\":2,\"name\":\"Tide\",\"air_date\":\"not a date\"}," +
            "{\"episode_number\":3,\"name\":\"\"}," +
            "{\"name\":\"No number\"}]}";
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, body, r => seen = r));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        var episodes = await provider.GetSeasonAsync("1399", 2, bypassCache: false, CancellationToken.None);

        Assert.Equal("/3/tv/1399/season/2", seen!.RequestUri!.AbsolutePath);
        Assert.NotNull(episodes);
        Assert.Equal(2, episodes.Count);
        Assert.Equal(new EpisodeCandidate(1, "Arrival", "A boat.", "2018-01-05", "/a.jpg"), episodes[0]);
        Assert.Null(episodes[1].AirDate);
    }

    [Fact]
    public async Task SeasonNotFound_ReturnsNull()
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.NotFound, "{}"));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        Assert.Null(await provider.GetSeasonAsync("1399", 9, bypassCache: false, CancellationToken.None));
    }

    [Fact]
    public async Task SeasonWithANonNumericShowId_IsRejected()
    {
        using var client = ClientFor(new CannedHandler(HttpStatusCode.OK, "{}"));
        var provider = new TmdbMetadataProvider(client, new FixedKey(Token));

        await Assert.ThrowsAsync<MetadataProviderException>(() => provider.GetSeasonAsync("../1", 1, false, CancellationToken.None));
    }

    [Fact]
    public async Task GenresAreReadFromDetails_AndFromSearchIds()
    {
        using var details = ClientFor(new CannedHandler(HttpStatusCode.OK, "{\"title\":\"Harbor Lights\",\"release_date\":\"2019-05-01\",\"genres\":[{\"id\":18,\"name\":\"Drama\"},{\"id\":1,\"name\":\"Thriller\"}]}"));
        var found = await new TmdbMetadataProvider(details, new FixedKey(Token)).GetDetailsAsync(MetadataKind.Movie, "603", false, CancellationToken.None);
        Assert.Equal(new[] { "Drama", "Thriller" }, found!.Genres);

        using var search = ClientFor(new CannedHandler(HttpStatusCode.OK, "{\"results\":[{\"id\":5,\"name\":\"Harbor Show\",\"genre_ids\":[10765,18,99999]}]}"));
        var results = await new TmdbMetadataProvider(search, new FixedKey(Token)).SearchAsync(MetadataKind.TvShow, "harbor", null, CancellationToken.None);
        Assert.Equal(new[] { "Sci-Fi & Fantasy", "Drama" }, results[0].Genres);
    }
}
