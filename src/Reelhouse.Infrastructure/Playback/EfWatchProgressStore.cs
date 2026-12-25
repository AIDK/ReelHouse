using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Playback.Progress;
using Reelhouse.Domain.Playback;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Playback;

public sealed class EfWatchProgressStore(ReelhouseDbContext db) : IWatchProgressStore
{
    public Task<WatchProgress?> FindAsync(string userId, Guid mediaFileId, CancellationToken cancellationToken) =>
        db.WatchProgress.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && p.MediaFileId == mediaFileId, cancellationToken);

    public async Task SaveAsync(string userId, Guid mediaFileId, double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var row = await db.WatchProgress.FirstOrDefaultAsync(p => p.UserId == userId && p.MediaFileId == mediaFileId, cancellationToken);
        if (row is null)
        {
            db.WatchProgress.Add(WatchProgress.Create(userId, mediaFileId, positionSeconds, durationSeconds, watched, nowUtc));
        }
        else
        {
            row.Update(positionSeconds, durationSeconds, watched, nowUtc);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WatchProgress>> ListForFilesAsync(string userId, IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken) =>
        await db.WatchProgress.AsNoTracking()
            .Where(p => p.UserId == userId && mediaFileIds.Contains(p.MediaFileId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WatchProgress>> ListInProgressAsync(string userId, double minPositionSeconds, int take, CancellationToken cancellationToken) =>
        await db.WatchProgress.AsNoTracking()
            .Where(p => p.UserId == userId && !p.Watched && p.PositionSeconds >= minPositionSeconds)
            .OrderByDescending(p => p.UpdatedUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
}
