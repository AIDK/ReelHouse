using Reelhouse.Domain.Playback;

namespace Reelhouse.Application.Playback.Progress;

/// <summary>A small summary of one file's state for one account, for ticks and bars on cards.</summary>
public sealed record ProgressMark(bool Watched, double Fraction, DateTime UpdatedUtc = default);

/// <summary>One entry of the Continue Watching row. No file paths.</summary>
public sealed record ContinueItem(
    Guid FileId,
    string Title,
    string? Subtitle,
    Guid? PosterMatchId,
    double PositionSeconds,
    double DurationSeconds)
{
    public double Fraction => ProgressRules.Fraction(PositionSeconds, DurationSeconds);

    public string ResumeLabel => $"Resume from {ProgressRules.Clock(PositionSeconds)}";
}

/// <summary>Per-account watch progress: saving, resuming, watched marks and the Continue Watching list.</summary>
public sealed class WatchProgressService(IWatchProgressStore store, IPlaybackInfoLookup playback, TimeProvider time)
{
    public const int ContinueCount = 12;
    private const int MaxLookupBatch = 400;

    /// <summary>Saves the position the player reached. Unknown files and nonsense values are ignored.</summary>
    public async Task SaveAsync(string userId, Guid fileId, double positionSeconds, double durationHint, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var info = await playback.GetInfoAsync(fileId, cancellationToken);
        if (info is null)
        {
            return;
        }

        // The server's own duration wins; the browser's is used only when the file has none recorded.
        var duration = info.DurationSeconds is > 0 ? info.DurationSeconds.Value : durationHint;
        if (ProgressRules.Clean(positionSeconds, duration) is not var (position, total))
        {
            return;
        }

        // A title stays watched when it is played again; only "mark as unwatched" clears the mark.
        var existing = await store.FindAsync(userId, fileId, cancellationToken);
        var watched = existing?.Watched == true || ProgressRules.IsWatched(position, total);
        await store.SaveAsync(userId, fileId, position, total, watched, time.GetUtcNow().UtcDateTime, cancellationToken);
    }

    /// <summary>The position to offer for resuming, or null.</summary>
    public async Task<double?> GetResumeAsync(string userId, Guid fileId, CancellationToken cancellationToken)
    {
        var row = await store.FindAsync(userId, fileId, cancellationToken);
        return row is null ? null : ProgressRules.ResumePoint(row.PositionSeconds, row.DurationSeconds, row.Watched);
    }

    public async Task<ProgressMark?> GetMarkAsync(string userId, Guid fileId, CancellationToken cancellationToken)
    {
        var row = await store.FindAsync(userId, fileId, cancellationToken);
        return row is null ? null : ToMark(row);
    }

    public async Task SetWatchedAsync(string userId, Guid fileId, bool watched, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        var info = await playback.GetInfoAsync(fileId, cancellationToken);
        if (info is null)
        {
            return;
        }

        var existing = await store.FindAsync(userId, fileId, cancellationToken);
        var duration = info.DurationSeconds is > 0 ? info.DurationSeconds.Value : existing?.DurationSeconds ?? 0;
        var position = watched ? duration : 0;
        await store.SaveAsync(userId, fileId, position, duration, watched, time.GetUtcNow().UtcDateTime, cancellationToken);
    }

    /// <summary>Marks for a set of files, keyed by file id. Files with no progress are absent.</summary>
    public async Task<IReadOnlyDictionary<Guid, ProgressMark>> GetMarksAsync(string userId, IEnumerable<Guid> fileIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, ProgressMark>();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return result;
        }

        foreach (var batch in fileIds.Where(id => id != Guid.Empty).Distinct().Chunk(MaxLookupBatch))
        {
            foreach (var row in await store.ListForFilesAsync(userId, batch, cancellationToken))
            {
                var mark = ToMark(row);
                if (mark.Watched || mark.Fraction > 0)
                {
                    result[row.MediaFileId] = mark;
                }
            }
        }

        return result;
    }

    /// <summary>Started and unfinished titles of this account, most recently played first. Files that are gone are left out.</summary>
    public Task<IReadOnlyList<ContinueItem>> ContinueWatchingAsync(string userId, CancellationToken cancellationToken) =>
        ContinueWatchingAsync(userId, null, cancellationToken);

    /// <summary>The same list, limited to the files <paramref name="include"/> accepts, for a page about one kind of title.</summary>
    public async Task<IReadOnlyList<ContinueItem>> ContinueWatchingAsync(string userId, Func<Guid, bool>? include, CancellationToken cancellationToken)
    {
        var items = new List<ContinueItem>();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return items;
        }

        // Ask for more than shown, because files that have gone missing are dropped below.
        // A filtered list asks for everything in progress, so other kinds of title cannot crowd it out.
        var take = include is null ? ContinueCount * 2 : MaxLookupBatch;
        var rows = await store.ListInProgressAsync(userId, ProgressRules.MinResumeSeconds, take, cancellationToken);
        foreach (var row in rows)
        {
            if (include?.Invoke(row.MediaFileId) == false
                || ProgressRules.ResumePoint(row.PositionSeconds, row.DurationSeconds, row.Watched) is null)
            {
                continue;
            }

            var info = await playback.GetInfoAsync(row.MediaFileId, cancellationToken);
            if (info is null)
            {
                continue;
            }

            items.Add(new ContinueItem(row.MediaFileId, info.Title, info.Subtitle, info.PosterMatchId, row.PositionSeconds, row.DurationSeconds));
            if (items.Count == ContinueCount)
            {
                break;
            }
        }

        return items;
    }

    private static ProgressMark ToMark(WatchProgress row) =>
        new(row.Watched, row.Watched ? 1 : ProgressRules.Fraction(row.PositionSeconds, row.DurationSeconds), row.UpdatedUtc);
}
