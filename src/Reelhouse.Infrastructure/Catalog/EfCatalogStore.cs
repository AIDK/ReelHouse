using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Catalog;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Catalog;

/// <summary>
/// Movie titles: confirmed matches whose file is still present. Each query filters and orders on the entity
/// columns first, and only then projects, so EF can translate it to SQLite.
/// </summary>
public sealed class EfCatalogStore(ReelhouseDbContext db) : ICatalogStore
{
    private sealed record MovieRow(
        Guid MatchId,
        Guid LibraryId,
        string Title,
        int? Year,
        bool HasPoster,
        bool HasBackdrop,
        DateTime ConfirmedUtc,
        string? Overview);

    private IQueryable<MovieRow> ProjectRows(IQueryable<MetadataMatch> matches, IQueryable<MediaFile> files) =>
        matches
            .Join(files, m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId })
            .Select(x => new MovieRow(
                x.Match.Id,
                x.LibraryId,
                x.Match.Title,
                x.Match.Year,
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Poster),
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Backdrop),
                x.Match.ConfirmedUtc,
                x.Match.Overview));

    private IQueryable<MetadataMatch> Movies() =>
        db.MetadataMatches.Where(m => m.Kind == MediaKind.Movie);

    private IQueryable<MediaFile> PresentFiles() =>
        db.MediaFiles.Where(f => f.Status == FileStatus.Present);

    public async Task<(IReadOnlyList<CatalogTitle> Items, int Total)> ListMoviesAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var joined = Movies().Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId });
        var total = await joined.CountAsync(cancellationToken);

        var rows = await joined
            .OrderBy(x => x.Match.Title)
            .ThenBy(x => x.Match.Year)
            .Skip(skip)
            .Take(take)
            .Select(x => new MovieRow(
                x.Match.Id,
                x.LibraryId,
                x.Match.Title,
                x.Match.Year,
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Poster),
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Backdrop),
                x.Match.ConfirmedUtc,
                x.Match.Overview))
            .ToListAsync(cancellationToken);

        return (rows.Select(ToTitle).ToList(), total);
    }

    public async Task<IReadOnlyList<CatalogTitle>> RecentMoviesAsync(int take, CancellationToken cancellationToken)
    {
        var rows = await Movies()
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId })
            .OrderByDescending(x => x.Match.ConfirmedUtc)
            .Take(take)
            .Select(x => new MovieRow(
                x.Match.Id,
                x.LibraryId,
                x.Match.Title,
                x.Match.Year,
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Poster),
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Backdrop),
                x.Match.ConfirmedUtc,
                x.Match.Overview))
            .ToListAsync(cancellationToken);

        return rows.Select(ToTitle).ToList();
    }

    public async Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var rows = await Movies()
            .Where(m => m.Id == matchId)
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId })
            .Select(x => new MovieRow(
                x.Match.Id,
                x.LibraryId,
                x.Match.Title,
                x.Match.Year,
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Poster),
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Backdrop),
                x.Match.ConfirmedUtc,
                x.Match.Overview))
            .ToListAsync(cancellationToken);

        return rows.Count == 0 ? null : ToTitle(rows[0]);
    }

    public Task<int> CountUnmatchedFilesAsync(CancellationToken cancellationToken) =>
        PresentFiles().CountAsync(f => !db.MetadataMatches.Any(m => m.MediaFileId == f.Id), cancellationToken);

    private static CatalogTitle ToTitle(MovieRow row) =>
        new(row.MatchId, row.LibraryId, row.Title, row.Year, row.HasPoster, row.HasBackdrop, row.ConfirmedUtc, row.Overview);
}
