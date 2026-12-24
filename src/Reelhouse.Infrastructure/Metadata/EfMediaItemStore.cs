using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

internal sealed class EfMediaItemStore(ReelhouseDbContext db) : IMediaItemStore
{
    public async Task<IReadOnlyList<MediaFile>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await db.MediaFiles
            .Where(f => f.LibraryId == libraryId && f.Status == FileStatus.Present)
            .OrderBy(f => f.Path)
            .ToListAsync(cancellationToken);

    public Task<MediaFile?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        db.MediaFiles.FirstOrDefaultAsync(f => f.Id == mediaFileId, cancellationToken);
}
