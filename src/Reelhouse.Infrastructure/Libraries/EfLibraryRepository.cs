using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Libraries;
using Reelhouse.Domain.Libraries;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Libraries;

internal sealed class EfLibraryRepository(ReelhouseDbContext db) : ILibraryRepository
{
    public async Task<IReadOnlyList<MediaLibrary>> ListAsync(CancellationToken cancellationToken) =>
        await db.MediaLibraries
            .AsNoTracking()
            .OrderBy(l => l.Name)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        db.MediaLibraries.Add(library);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.MediaLibraries.FindAsync(new object[] { id }, cancellationToken);
        if (entity is null)
        {
            return false;
        }

        db.MediaLibraries.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
