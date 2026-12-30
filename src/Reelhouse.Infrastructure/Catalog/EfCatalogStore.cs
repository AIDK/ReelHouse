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
        string? Overview,
        Guid MediaFileId,
        string? Genres,
        double? DurationSeconds,
        double? VoteAverage,
        string? CollectionId,
        string? CollectionName);

    /// <summary>Movies that appear in lists: hidden ones are left out.</summary>
    private IQueryable<MetadataMatch> Movies() =>
        db.MetadataMatches.Where(m => m.Kind == MediaKind.Movie && !m.Hidden);

    /// <summary>Every matched movie, hidden or not, for opening a title by its link.</summary>
    private IQueryable<MetadataMatch> AllMovies() =>
        db.MetadataMatches.Where(m => m.Kind == MediaKind.Movie);

    private IQueryable<MediaFile> PresentFiles() =>
        db.MediaFiles.Where(f => f.Status == FileStatus.Present);

    public async Task<(IReadOnlyList<CatalogTitle> Items, int Total)> ListMoviesAsync(int skip, int take, BrowseQuery query, CancellationToken cancellationToken)
    {
        var movies = Movies();
        if (!string.IsNullOrEmpty(query.Search))
        {
            // SQLite LIKE ignores case for ASCII letters; wildcard characters typed by the visitor are escaped.
            var pattern = "%" + BrowseQuery.EscapeLike(query.Search) + "%";
            movies = movies.Where(m => EF.Functions.Like(m.Title, pattern, "\\"));
        }

        if (query.Year is { } year)
        {
            movies = movies.Where(m => m.Year == year);
        }

        if (!string.IsNullOrEmpty(query.Genre))
        {
            var genrePattern = "%|" + BrowseQuery.EscapeLike(query.Genre) + "|%";
            movies = movies.Where(m => m.Genres != null && EF.Functions.Like(m.Genres, genrePattern, "\\"));
        }

        var joined = movies.Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId, f.DurationSeconds });
        var total = await joined.CountAsync(cancellationToken);

        var ordered = query.Sort switch
        {
            BrowseSort.Recent => joined.OrderByDescending(x => x.Match.ConfirmedUtc).ThenBy(x => x.Match.Title),
            BrowseSort.Rating => joined.OrderByDescending(x => x.Match.VoteAverage).ThenBy(x => x.Match.Title),
            BrowseSort.Year => joined.OrderByDescending(x => x.Match.Year).ThenBy(x => x.Match.Title),
            _ => joined.OrderBy(x => x.Match.Title).ThenBy(x => x.Match.Year),
        };

        var rows = await ordered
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
                x.Match.Overview,
                x.Match.MediaFileId,
                x.Match.Genres,
                x.DurationSeconds,
                x.Match.VoteAverage,
                x.Match.CollectionId,
                x.Match.CollectionName))
            .ToListAsync(cancellationToken);

        return (rows.Select(ToTitle).ToList(), total);
    }

    public async Task<IReadOnlyList<int>> ListMovieYearsAsync(CancellationToken cancellationToken) =>
        await Movies()
            .Where(m => m.Year != null)
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => m.Year!.Value)
            .Distinct()
            .OrderByDescending(y => y)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListMovieGenresAsync(CancellationToken cancellationToken)
    {
        var stored = await Movies()
            .Where(m => m.Genres != null)
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => m.Genres!)
            .Distinct()
            .ToListAsync(cancellationToken);
        return stored
            .SelectMany(GenreList.Split)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<CatalogTitle>> RecentMoviesAsync(int take, CancellationToken cancellationToken)
    {
        var rows = await Movies()
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId, f.DurationSeconds })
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
                x.Match.Overview,
                x.Match.MediaFileId,
                x.Match.Genres,
                x.DurationSeconds,
                x.Match.VoteAverage,
                x.Match.CollectionId,
                x.Match.CollectionName))
            .ToListAsync(cancellationToken);

        return rows.Select(ToTitle).ToList();
    }

    public async Task<CatalogTitle?> FindMovieAsync(Guid matchId, CancellationToken cancellationToken)
    {
        var rows = await AllMovies()
            .Where(m => m.Id == matchId)
            .Join(PresentFiles(), m => m.MediaFileId, f => f.Id, (m, f) => new { Match = m, f.LibraryId, f.DurationSeconds })
            .Select(x => new MovieRow(
                x.Match.Id,
                x.LibraryId,
                x.Match.Title,
                x.Match.Year,
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Poster),
                db.ArtworkRecords.Any(a => a.MetadataMatchId == x.Match.Id && a.Kind == ArtworkKind.Backdrop),
                x.Match.ConfirmedUtc,
                x.Match.Overview,
                x.Match.MediaFileId,
                x.Match.Genres,
                x.DurationSeconds,
                x.Match.VoteAverage,
                x.Match.CollectionId,
                x.Match.CollectionName))
            .ToListAsync(cancellationToken);

        return rows.Count == 0 ? null : ToTitle(rows[0]);
    }

    public Task<int> CountUnmatchedFilesAsync(CancellationToken cancellationToken) =>
        PresentFiles().CountAsync(f => !db.MetadataMatches.Any(m => m.MediaFileId == f.Id), cancellationToken);

    private static CatalogTitle ToTitle(MovieRow row) =>
        new(row.MatchId, row.LibraryId, row.Title, row.Year, row.HasPoster, row.HasBackdrop, row.ConfirmedUtc, row.Overview, row.MediaFileId, GenreList.Split(row.Genres), row.DurationSeconds,
            row.VoteAverage > 0 ? row.VoteAverage : null, row.CollectionId, row.CollectionName);
}
