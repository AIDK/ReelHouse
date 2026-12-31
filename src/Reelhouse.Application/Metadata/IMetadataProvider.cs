namespace Reelhouse.Application.Metadata;

public enum MetadataKind
{
    Movie = 1,
    TvShow = 2,
}

/// <summary>One possible match from a provider. ProviderId is the provider's own identifier.</summary>
public sealed record MetadataCandidate(
    string ProviderId,
    string Title,
    int? Year,
    string? OriginalTitle = null,
    string? Overview = null,
    string? PosterPath = null,
    string? BackdropPath = null,
    IReadOnlyList<string>? Genres = null,
    // Rating, collection: only a details reply carries these. A null rating means "not asked", so the collection is unknown too.
    double? Rating = null,
    string? CollectionId = null,
    string? CollectionName = null,
    // Only a show's details reply carries a status.
    Reelhouse.Domain.Metadata.ShowStatus? Status = null);

/// <summary>Searches an optional online metadata provider. Implemented in Infrastructure.</summary>
public interface IMetadataProvider
{
    Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataKind kind, string title, int? year, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches the latest title and year for one provider id. Returns null when the provider no longer has it.
    /// bypassCache asks a caching provider to call the service anyway.
    /// </summary>
    Task<MetadataCandidate?> GetDetailsAsync(MetadataKind kind, string providerId, bool bypassCache, CancellationToken cancellationToken);

    /// <summary>
    /// The episodes of one season of a show, or null when the provider has no such season or cannot give episode
    /// details. Providers that do not support it keep this default.
    /// </summary>
    Task<IReadOnlyList<EpisodeCandidate>?> GetSeasonAsync(string showProviderId, int season, bool bypassCache, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EpisodeCandidate>?>(null);
}

/// <summary>Reads the user's provider key. Implemented in Infrastructure; the key never leaves the server.</summary>
public interface IMetadataApiKeyReader
{
    Task<string?> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>A provider problem, with a message that is safe to show the user. Never includes the key or raw responses.</summary>
public sealed class MetadataProviderException(string safeMessage) : Exception(safeMessage);
