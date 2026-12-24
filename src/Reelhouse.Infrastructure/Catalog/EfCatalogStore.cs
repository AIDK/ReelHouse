using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Catalog;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Catalog;

/// <summary>Movie titles: confirmed matches whose file is still present. Shows come with the TV pass.</summary>
internal sealed class EfCatalogStore(ReelhouseDbContext db) : ICatalogStore
{
    private IQueryable<CatalogTitle> MovieTitles() =>
        db.MetadataMatches
            .Where(m => m.Kind == MediaKind.Movie)
            .Join(
                db.MediaFiles.Where(f => f.Status == FileStatus.Present),
                m => m.MediaFileId,
                f => f.Id,
                (m, f) => new CatalogTitle(
                    m.Id,
                    f.LibraryId,
                    m.Title,
                    m.Year,
                    db.ArtworkRecords.Any(a => a.MetadataMatchId == m.Id && a.Kind == ArtworkKind.Poster),
                    db.ArtworkRecords.Any(a => a.MetadataMatchId == m.Id && a.Kind == ArtworkKind.Backdrop),
                    m.ConfirmedUtc));

    public async Task<(IReadOnlyList<CatalogTitle> Items, int Total)> ListMoviesAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var query = MovieTitles();
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(t => t.Title)
            .ThenBy(t => t.Year)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyList<CatalogTitle>> RecentMoviesAsync(int take, CancellationToken cancellationToken) =>
        await MovieTitles()
            .OrderByDescending(t => t.ConfirmedUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken) =>
        MovieTitles().FirstOrDefaultAsync(t => t.MatchId == matchId, cancellationToken);

    public Task<int> CountUnmatchedFilesAsync(CancellationToken cancellationToken) =>
        db.MediaFiles.CountAsync(
            f => f.Status == FileStatus.Present && !db.MetadataMatches.Any(m => m.MediaFileId == f.Id),
            cancellationToken);
}
