using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Scanning;

internal sealed class EfScanTargets(ReelhouseDbContext db) : IScanTargets
{
    public async Task<ScanTarget?> FindAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var library = await db.MediaLibraries
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == libraryId, cancellationToken);

        return library is null ? null : new ScanTarget(library.Id, library.RootPath);
    }
}
