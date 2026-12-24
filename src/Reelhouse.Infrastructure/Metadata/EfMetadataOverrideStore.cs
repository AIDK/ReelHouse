using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

internal sealed class EfMetadataOverrideStore(ReelhouseDbContext db) : IMetadataOverrideStore
{
    public Task<MetadataOverride?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        db.MetadataOverrides.FirstOrDefaultAsync(o => o.MediaFileId == mediaFileId, cancellationToken);

    public async Task SaveAsync(MetadataOverride metadataOverride, CancellationToken cancellationToken)
    {
        if (db.Entry(metadataOverride).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
        {
            db.MetadataOverrides.Add(metadataOverride);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
