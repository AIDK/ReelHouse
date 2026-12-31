using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Artwork;

/// <summary>Where a refresh of all artwork has got to.</summary>
public sealed record ArtworkRefreshProgress(bool Running, int Total, int Done, int Failed, string? LastProblem, DateTime? FinishedUtc);

/// <summary>
/// Downloads the posters and backdrops of every matched movie and show again at the current sizes, and fills in the
/// rating (and a movie's collection, a show's status) of titles matched before those were stored. A picture already stored at that size is skipped,
/// so running it twice costs almost nothing. One failing title never stops the rest.
/// </summary>
public sealed class ArtworkRefreshService(
    ILibraryRepository libraries,
    IMetadataMatchStore movieMatches,
    IShowMatchStore showMatches,
    IMetadataProvider provider,
    ArtworkService artwork)
{
    public async Task RunAsync(Action<ArtworkRefreshProgress> report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        var work = new List<(MetadataKind Kind, string ProviderId, Guid MatchId, MetadataMatch? Movie, ShowMatch? Show)>();
        foreach (var library in await libraries.ListAsync(cancellationToken))
        {
            if (library.Kind == LibraryKind.Movies)
            {
                work.AddRange((await movieMatches.ListAsync(library.Id, cancellationToken)).Select(m => (MetadataKind.Movie, m.ProviderId, m.Id, (MetadataMatch?)m, (ShowMatch?)null)));
            }
            else
            {
                work.AddRange((await showMatches.ListAsync(library.Id, cancellationToken)).Select(m => (MetadataKind.TvShow, m.ProviderId, m.Id, (MetadataMatch?)null, (ShowMatch?)m)));
            }
        }

        var done = 0;
        var failed = 0;
        string? lastProblem = null;
        report(new ArtworkRefreshProgress(true, work.Count, 0, 0, null, null));

        foreach (var (kind, providerId, matchId, movie, show) in work)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // A title with no rating yet skips the cache, whose older replies do not carry one.
                var bypassCache = movie is { VoteAverage: null } || show is { VoteAverage: null };
                var details = await provider.GetDetailsAsync(kind, providerId, bypassCache, cancellationToken);

                // Read again before saving: the run is long, and the title may have been removed meanwhile.
                if (movie is not null && details?.Rating is not null
                    && await movieMatches.FindAsync(movie.MediaFileId, cancellationToken) is { } current
                    && current.ProviderId == providerId)
                {
                    current.SetRatingAndCollection(details.Rating, details.CollectionId, details.CollectionName);
                    await movieMatches.SaveAsync(current, cancellationToken);
                }

                if (show is not null && details?.Rating is not null
                    && await showMatches.FindAsync(show.LibraryId, show.ShowKey, cancellationToken) is { } currentShow
                    && currentShow.ProviderId == providerId)
                {
                    currentShow.SetRatingAndStatus(details.Rating, details.Status);
                    await showMatches.SaveAsync(currentShow, cancellationToken);
                }

                var problem = details is null
                    ? "The provider no longer has a title."
                    : await artwork.FetchForMatchAsync(matchId, details.PosterPath, details.BackdropPath, cancellationToken);
                if (problem is not null)
                {
                    failed++;
                    lastProblem = problem;
                }
            }
            catch (MetadataProviderException ex)
            {
                failed++;
                lastProblem = ex.Message;
            }
            catch (ArtworkException ex)
            {
                failed++;
                lastProblem = ex.Message;
            }

            done++;
            report(new ArtworkRefreshProgress(true, work.Count, done, failed, lastProblem, null));
        }

        report(new ArtworkRefreshProgress(false, work.Count, done, failed, lastProblem, DateTime.UtcNow));
    }
}
