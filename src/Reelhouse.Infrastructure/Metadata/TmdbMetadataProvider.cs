using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;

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

        using var document = await GetJsonAsync(BuildPath(kind, title, year), cancellationToken)
            ?? throw new MetadataProviderException("TMDB sent an empty reply.");
        return ReadResults(document.RootElement, kind);
    }

    public async Task<MetadataCandidate?> GetDetailsAsync(
        MetadataKind kind,
        string providerId,
        bool bypassCache,
        CancellationToken cancellationToken)
    {
        // TMDB ids are whole numbers. Anything else never reaches the URL.
        if (string.IsNullOrEmpty(providerId) || providerId.Length > 20 || !providerId.All(char.IsAsciiDigit))
        {
            throw new MetadataProviderException("That provider id is not valid.");
        }

        var endpoint = kind == MetadataKind.Movie ? "movie" : "tv";
        try
        {
            using var document = await GetJsonAsync($"{endpoint}/{providerId}", cancellationToken, allowNotFound: true);
            if (document is null)
            {
                return null;
            }

            return ReadDetails(document.RootElement, kind, providerId);
        }
        catch (JsonException)
        {
            throw new MetadataProviderException("TMDB sent a reply that could not be read.");
        }
    }

    public async Task<IReadOnlyList<EpisodeCandidate>?> GetSeasonAsync(
        string showProviderId,
        int season,
        bool bypassCache,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(showProviderId) || showProviderId.Length > 20 || !showProviderId.All(char.IsAsciiDigit))
        {
            throw new MetadataProviderException("That provider id is not valid.");
        }

        if (season is < 0 or > 1000)
        {
            return null;
        }

        try
        {
            using var document = await GetJsonAsync(
                $"tv/{showProviderId}/season/{season.ToString(CultureInfo.InvariantCulture)}",
                cancellationToken,
                allowNotFound: true);
            return document is null ? null : ReadSeason(document.RootElement);
        }
        catch (JsonException)
        {
            throw new MetadataProviderException("TMDB sent a reply that could not be read.");
        }
    }

    private const int MaxEpisodesPerSeason = 500;

    private static IReadOnlyList<EpisodeCandidate> ReadSeason(JsonElement root)
    {
        var episodes = new List<EpisodeCandidate>();
        if (!root.TryGetProperty("episodes", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return episodes;
        }

        foreach (var item in items.EnumerateArray())
        {
            if (episodes.Count >= MaxEpisodesPerSeason)
            {
                break;
            }

            if (!item.TryGetProperty("episode_number", out var number) || number.ValueKind != JsonValueKind.Number
                || !number.TryGetInt32(out var episode) || episode < 0)
            {
                continue;
            }

            var name = ReadText(item, "name", 300);
            if (name is null)
            {
                continue;
            }

            var airDate = ReadText(item, "air_date", 10);
            episodes.Add(new EpisodeCandidate(
                episode,
                name,
                ReadText(item, "overview", 1500),
                airDate is { Length: 10 } && DateOnly.TryParseExact(airDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? airDate : null,
                ReadText(item, "still_path", 80)));
        }

        return episodes;
    }

    /// <summary>
    /// Sends one GET with the bearer token, one request at a time and at least 300 ms apart.
    /// Returns null for a 404 when allowNotFound is set. Other failures become safe messages.
    /// </summary>
    private async Task<JsonDocument?> GetJsonAsync(string path, CancellationToken cancellationToken, bool allowNotFound = false)
    {
        var key = await keys.ReadAsync(cancellationToken)
            ?? throw new MetadataProviderException("No TMDB key is set. Add one in Settings.");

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

                if (allowNotFound && response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new MetadataProviderException($"TMDB answered with status {(int)response.StatusCode}. Try again later.");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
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

    private static MetadataCandidate? ReadDetails(JsonElement root, MetadataKind kind, string providerId)
    {
        var titleField = kind == MetadataKind.Movie ? "title" : "name";
        var dateField = kind == MetadataKind.Movie ? "release_date" : "first_air_date";

        if (!root.TryGetProperty(titleField, out var name) || name.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var title = name.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var (collectionId, collectionName) = ReadCollection(root);

        return new MetadataCandidate(
            providerId,
            title,
            ReadYear(root, dateField),
            ReadText(root, kind == MetadataKind.Movie ? "original_title" : "original_name"),
            ReadText(root, "overview", MaxOverviewLength),
            ReadText(root, "poster_path"),
            ReadText(root, "backdrop_path"),
            ReadGenreNames(root),
            ReadRating(root),
            collectionId,
            collectionName,
            kind == MetadataKind.TvShow ? ReadStatus(root) : null);
    }

    /// <summary>A show's "status". Anything that has not finished counts as continuing; no status is unknown.</summary>
    private static ShowStatus? ReadStatus(JsonElement root) => ReadText(root, "status", 40) switch
    {
        null => null,
        "Ended" or "Canceled" => ShowStatus.Ended,
        _ => ShowStatus.Continuing,
    };

    /// <summary>"vote_average" from a details reply. A reply without it counts as no votes, so it is not asked for again.</summary>
    private static double ReadRating(JsonElement root) =>
        root.TryGetProperty("vote_average", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var rating)
            ? rating
            : 0;

    /// <summary>"belongs_to_collection": {"id":.., "name":..}, or null for a film that stands alone.</summary>
    private static (string? Id, string? Name) ReadCollection(JsonElement root) =>
        root.TryGetProperty("belongs_to_collection", out var item) && item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var number)
            ? (number.ToString(CultureInfo.InvariantCulture), ReadText(item, "name", 190))
            : (null, null);

    private const int MaxOverviewLength = 300;

    /// <summary>Genre names from a details reply ("genres": [{"id":.., "name":..}]).</summary>
    private static IReadOnlyList<string>? ReadGenreNames(JsonElement root)
    {
        if (!root.TryGetProperty("genres", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var names = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && ReadText(item, "name", 40) is { } name)
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Genre names from a search result's "genre_ids", using TMDB's fixed id list. Unknown ids are skipped.</summary>
    private static IReadOnlyList<string>? ReadGenreIds(JsonElement item, MetadataKind kind)
    {
        if (!item.TryGetProperty("genre_ids", out var ids) || ids.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var table = kind == MetadataKind.Movie ? MovieGenres : TvGenres;
        var names = new List<string>();
        foreach (var id in ids.EnumerateArray())
        {
            if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number) && table.TryGetValue(number, out var name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static readonly Dictionary<int, string> MovieGenres = new()
    {
        [28] = "Action", [12] = "Adventure", [16] = "Animation", [35] = "Comedy", [80] = "Crime", [99] = "Documentary",
        [18] = "Drama", [10751] = "Family", [14] = "Fantasy", [36] = "History", [27] = "Horror", [10402] = "Music",
        [9648] = "Mystery", [10749] = "Romance", [878] = "Science Fiction", [10770] = "TV Movie", [53] = "Thriller",
        [10752] = "War", [37] = "Western",
    };

    private static readonly Dictionary<int, string> TvGenres = new()
    {
        [10759] = "Action & Adventure", [16] = "Animation", [35] = "Comedy", [80] = "Crime", [99] = "Documentary",
        [18] = "Drama", [10751] = "Family", [10762] = "Kids", [9648] = "Mystery", [10763] = "News", [10764] = "Reality",
        [10765] = "Sci-Fi & Fantasy", [10766] = "Soap", [10767] = "Talk", [10768] = "War & Politics", [37] = "Western",
    };

    private static string? ReadText(JsonElement item, string field, int maxLength = int.MaxValue)
    {
        if (!item.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd() + "...";
    }

    private static int? ReadYear(JsonElement item, string dateField) =>
        item.TryGetProperty(dateField, out var date) && date.ValueKind == JsonValueKind.String
        && date.GetString() is { Length: >= 4 } text
        && int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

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
        var originalField = kind == MetadataKind.Movie ? "original_title" : "original_name";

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

            results.Add(new MetadataCandidate(
                id.GetInt64().ToString(CultureInfo.InvariantCulture),
                title,
                ReadYear(item, dateField),
                ReadText(item, originalField),
                ReadText(item, "overview", MaxOverviewLength),
                ReadText(item, "poster_path"),
                ReadText(item, "backdrop_path"),
                ReadGenreIds(item, kind)));
        }

        return results;
    }
}
