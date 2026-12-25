using Reelhouse.Domain.Playback;

namespace Reelhouse.Application.Playback.Progress;

/// <summary>Storage for watch progress. Every call is for one account; implementations never mix accounts.</summary>
public interface IWatchProgressStore
{
    Task<WatchProgress?> FindAsync(string userId, Guid mediaFileId, CancellationToken cancellationToken);

    /// <summary>Creates the row or updates it.</summary>
    Task SaveAsync(string userId, Guid mediaFileId, double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<WatchProgress>> ListForFilesAsync(string userId, IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken);

    /// <summary>Rows that were started and not watched, most recently played first.</summary>
    Task<IReadOnlyList<WatchProgress>> ListInProgressAsync(string userId, double minPositionSeconds, int take, CancellationToken cancellationToken);
}

/// <summary>What the watch page needs to look up one file's details (title, duration). Implemented by <see cref="PlaybackService"/>.</summary>
public interface IPlaybackInfoLookup
{
    Task<PlaybackInfo?> GetInfoAsync(Guid fileId, CancellationToken cancellationToken);
}
