using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

public sealed class EfEpisodeInfoStore(ReelhouseDbContext db) : IEpisodeInfoStore
{
    public async Task<IReadOnlyList<EpisodeInfo>> ListAsync(Guid showMatchId, CancellationToken cancellationToken) =>
        await db.EpisodeInfos.Where(e => e.ShowMatchId == showMatchId).ToListAsync(cancellationToken);

    public Task<EpisodeInfo?> FindAsync(Guid showMatchId, int season, int episode, CancellationToken cancellationToken) =>
        db.EpisodeInfos.AsNoTracking().FirstOrDefaultAsync(e => e.ShowMatchId == showMatchId && e.Season == season && e.Episode == episode, cancellationToken);

    public Task<EpisodeInfo?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.EpisodeInfos.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task SaveAsync(EpisodeInfo info, CancellationToken cancellationToken)
    {
        if (db.Entry(info).State == EntityState.Detached)
        {
            db.EpisodeInfos.Add(info);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(IReadOnlyCollection<EpisodeInfo> infos, CancellationToken cancellationToken)
    {
        db.EpisodeInfos.RemoveRange(infos);
        await db.SaveChangesAsync(cancellationToken);
    }
}
