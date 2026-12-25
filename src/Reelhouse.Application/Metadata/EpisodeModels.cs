using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>One episode as a provider describes it.</summary>
public sealed record EpisodeCandidate(int Episode, string Title, string? Overview, string? AirDate, string? StillPath);

/// <summary>Stored episode details. Implemented in Infrastructure.</summary>
public interface IEpisodeInfoStore
{
    Task<IReadOnlyList<EpisodeInfo>> ListAsync(Guid showMatchId, CancellationToken cancellationToken);

    Task<EpisodeInfo?> FindAsync(Guid showMatchId, int season, int episode, CancellationToken cancellationToken);

    Task<EpisodeInfo?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task SaveAsync(EpisodeInfo info, CancellationToken cancellationToken);

    Task RemoveAsync(IReadOnlyCollection<EpisodeInfo> infos, CancellationToken cancellationToken);
}
