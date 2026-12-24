using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>Read-only access to scan history for the admin pages.</summary>
public sealed class ScanJobReader(ReelhouseDbContext db)
{
    public async Task<IReadOnlyList<ScanJob>> ListRecentAsync(int count, CancellationToken cancellationToken) =>
        await db.ScanJobs
            .AsNoTracking()
            .OrderByDescending(j => j.CreatedUtc)
            .Take(count)
            .ToListAsync(cancellationToken);
}
