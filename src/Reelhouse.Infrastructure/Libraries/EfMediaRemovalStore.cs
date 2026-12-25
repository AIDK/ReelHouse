using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Removal;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Libraries;

internal sealed class EfMediaRemovalStore(ReelhouseDbContext db) : IMediaRemovalStore
{
    public async Task RemoveRecordsAsync(IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken)
    {
        if (mediaFileIds.Count == 0)
        {
            return;
        }

        var ids = mediaFileIds.ToList();
        db.WatchProgress.RemoveRange(await db.WatchProgress.Where(p => ids.Contains(p.MediaFileId)).ToListAsync(cancellationToken));
        db.MetadataOverrides.RemoveRange(await db.MetadataOverrides.Where(o => ids.Contains(o.MediaFileId)).ToListAsync(cancellationToken));
        db.MetadataMatches.RemoveRange(await db.MetadataMatches.Where(m => ids.Contains(m.MediaFileId)).ToListAsync(cancellationToken));
        db.MediaFiles.RemoveRange(await db.MediaFiles.Where(f => ids.Contains(f.Id)).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
    }
}
