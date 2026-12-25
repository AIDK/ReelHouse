using Reelhouse.Application.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// Wraps the TMDB provider with the response cache. Search results are kept for 7 days and details for 30.
/// A failed call is never cached, so the next attempt goes to the provider again.
/// </summary>
public sealed class CachingMetadataProvider(IMetadataProvider inner, ProviderResponseCache cache) : IMetadataProvider
{
    public static readonly TimeSpan SearchLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan DetailsLifetime = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(
        MetadataKind kind,
        string title,
        int? year,
        CancellationToken cancellationToken)
    {
        var key = $"search|{kind}|{title.Trim().ToUpperInvariant()}|{year?.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        if (cache.TryGet<List<MetadataCandidate>>(key, out var cached))
        {
            return cached!;
        }

        var results = await inner.SearchAsync(kind, title, year, cancellationToken);
        cache.Set(key, results.ToList(), SearchLifetime);
        return results;
    }

    public static readonly TimeSpan SeasonLifetime = TimeSpan.FromDays(7);

    public async Task<IReadOnlyList<EpisodeCandidate>?> GetSeasonAsync(
        string showProviderId,
        int season,
        bool bypassCache,
        CancellationToken cancellationToken)
    {
        var key = $"season|{showProviderId}|{season}";
        if (!bypassCache && cache.TryGet<List<EpisodeCandidate>>(key, out var cached))
        {
            return cached;
        }

        var episodes = await inner.GetSeasonAsync(showProviderId, season, bypassCache, cancellationToken);
        if (episodes is not null)
        {
            cache.Set(key, episodes.ToList(), SeasonLifetime);
        }

        return episodes;
    }

    public async Task<MetadataCandidate?> GetDetailsAsync(
        MetadataKind kind,
        string providerId,
        bool bypassCache,
        CancellationToken cancellationToken)
    {
        var key = $"details|{kind}|{providerId}";
        if (!bypassCache && cache.TryGet<MetadataCandidate>(key, out var cached))
        {
            return cached;
        }

        var details = await inner.GetDetailsAsync(kind, providerId, bypassCache, cancellationToken);
        if (details is not null)
        {
            cache.Set(key, details, DetailsLifetime);
        }

        return details;
    }
}
