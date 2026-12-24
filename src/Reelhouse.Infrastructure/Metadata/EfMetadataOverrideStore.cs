using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

internal sealed class EfMetadataOverrideStore(ReelhouseDbContext db) : IMetadataOverrideStore
{
    public Task<MetadataOverride?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        db.MetadataOverrides.FirstOrDefaultAsync(o => o.MediaFileId == mediaFileId, cancellationToken);

    public async Task<IReadOnlyList<MetadataOverride>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await db.MetadataOverrides
            .Where(o => db.MediaFiles.Any(f => f.Id == o.MediaFileId && f.LibraryId == libraryId))
            .ToListAsync(cancellationToken);

    public async Task SaveAsync(MetadataOverride metadataOverride, CancellationToken cancellationToken)
    {
        if (db.Entry(metadataOverride).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
        {
            db.MetadataOverrides.Add(metadataOverride);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken)
    {
        var correction = await FindAsync(mediaFileId, cancellationToken);
        if (correction is null)
        {
            return false;
        }

        db.MetadataOverrides.Remove(correction);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
