using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

public sealed class EfShowMatchStore(ReelhouseDbContext db) : IShowMatchStore
{
    public async Task<IReadOnlyList<ShowMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
        await db.ShowMatches.Where(m => m.LibraryId == libraryId).ToListAsync(cancellationToken);

    public Task<ShowMatch?> FindAsync(Guid libraryId, string showKey, CancellationToken cancellationToken) =>
        db.ShowMatches.FirstOrDefaultAsync(m => m.LibraryId == libraryId && m.ShowKey == showKey, cancellationToken);

    public async Task SaveAsync(ShowMatch match, CancellationToken cancellationToken)
    {
        if (db.Entry(match).State == EntityState.Detached)
        {
            db.ShowMatches.Add(match);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid showMatchId, CancellationToken cancellationToken)
    {
        var match = await db.ShowMatches.FirstOrDefaultAsync(m => m.Id == showMatchId, cancellationToken);
        if (match is null)
        {
            return false;
        }

        db.ShowMatches.Remove(match);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
