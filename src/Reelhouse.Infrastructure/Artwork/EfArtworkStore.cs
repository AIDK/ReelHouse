using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Artwork;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Artwork;

public sealed class EfArtworkStore(ReelhouseDbContext db) : IArtworkStore
{
    public async Task<IReadOnlyList<ArtworkRecord>> ListForMatchAsync(Guid metadataMatchId, CancellationToken cancellationToken) =>
        await db.ArtworkRecords.Where(a => a.MetadataMatchId == metadataMatchId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ArtworkRecord>> ListForLibraryAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await db.ArtworkRecords
            .Where(a => db.MetadataMatches.Any(m => m.Id == a.MetadataMatchId
                && db.MediaFiles.Any(f => f.Id == m.MediaFileId && f.LibraryId == libraryId))
                || db.ShowMatches.Any(s => s.Id == a.MetadataMatchId && s.LibraryId == libraryId))
            .ToListAsync(cancellationToken);

    public async Task SaveAsync(ArtworkRecord record, CancellationToken cancellationToken)
    {
        if (db.Entry(record).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
        {
            db.ArtworkRecords.Add(record);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(ArtworkRecord record, CancellationToken cancellationToken)
    {
        db.ArtworkRecords.Remove(record);
        await db.SaveChangesAsync(cancellationToken);
    }
}
