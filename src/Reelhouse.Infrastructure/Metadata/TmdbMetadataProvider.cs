using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Reelhouse.Application.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// TMDB search. The user's read access token is sent in the Authorization header, never in the URL.
/// Requests run one at a time with a minimum gap between them, to stay within TMDB's rate limits.
/// </summary>
public sealed class TmdbMetadataProvider(HttpClient http, IMetadataApiKeyReader keys) : IMetadataProvider
{
    public const int MaxResults = 10;

    private static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(300);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastRequestUtc = DateTime.MinValue;

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(
        MetadataKind kind,
        string title,
        int? year,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return Array.Empty<MetadataCandidate>();
        }

        var key = await keys.ReadAsync(cancellationToken)
            ?? throw new MetadataProviderException("No TMDB key is set. Add one in Settings.");

        var path = BuildPath(kind, title, year);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            await Gate.WaitAsync(cancellationToken);
            try
            {
                var wait = _lastRequestUtc + MinimumGap - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken);
                }

                using var response = await http.SendAsync(request, cancellationToken);
                _lastRequestUtc = DateTime.UtcNow;

                if (!response.IsSuccessStatusCode)
                {
                    throw new MetadataProviderException($"TMDB answered with status {(int)response.StatusCode}. Try again later.");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                return ReadResults(document.RootElement, kind);
            }
            finally
            {
                Gate.Release();
            }
        }
        catch (HttpRequestException)
        {
            throw new MetadataProviderException("TMDB could not be reached. Check the connection and try again.");
        }
        catch (JsonException)
        {
            throw new MetadataProviderException("TMDB sent a reply that could not be read.");
        }
    }

    private static string BuildPath(MetadataKind kind, string title, int? year)
    {
        var endpoint = kind == MetadataKind.Movie ? "search/movie" : "search/tv";
        var path = $"{endpoint}?query={Uri.EscapeDataString(title.Trim())}&include_adult=false";
        if (year is int value)
        {
            var yearParameter = kind == MetadataKind.Movie ? "year" : "first_air_date_year";
            path += $"&{yearParameter}={value.ToString(CultureInfo.InvariantCulture)}";
        }

        return path;
    }

    private static IReadOnlyList<MetadataCandidate> ReadResults(JsonElement root, MetadataKind kind)
    {
        var results = new List<MetadataCandidate>();
        if (!root.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        var titleField = kind == MetadataKind.Movie ? "title" : "name";
        var dateField = kind == MetadataKind.Movie ? "release_date" : "first_air_date";

        foreach (var item in items.EnumerateArray())
        {
            if (results.Count >= MaxResults)
            {
                break;
            }

            if (!item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number
                || !item.TryGetProperty(titleField, out var name) || name.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var title = name.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            int? year = null;
            if (item.TryGetProperty(dateField, out var date) && date.ValueKind == JsonValueKind.String
                && date.GetString() is { Length: >= 4 } text
                && int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                year = parsed;
            }

            results.Add(new MetadataCandidate(id.GetInt64().ToString(CultureInfo.InvariantCulture), title, year));
        }

        return results;
    }
}
