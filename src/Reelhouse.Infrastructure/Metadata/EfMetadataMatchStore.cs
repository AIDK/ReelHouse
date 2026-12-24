using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

internal sealed class EfMetadataMatchStore(ReelhouseDbContext db) : IMetadataMatchStore
{
    public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        db.MetadataMatches.FirstOrDefaultAsync(m => m.MediaFileId == mediaFileId, cancellationToken);

    public async Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await db.MetadataMatches
            .Where(m => db.MediaFiles.Any(f => f.Id == m.MediaFileId && f.LibraryId == libraryId))
            .ToListAsync(cancellationToken);

    public async Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken)
    {
        if (db.Entry(match).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
        {
            db.MetadataMatches.Add(match);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken)
    {
        var match = await FindAsync(mediaFileId, cancellationToken);
        if (match is null)
        {
            return false;
        }

        db.MetadataMatches.Remove(match);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
