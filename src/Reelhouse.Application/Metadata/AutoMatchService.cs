using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Metadata;

/// <summary>
/// What one automatic matching run did. Stopped holds a message that is safe to show when the provider
/// could not be used (no key, no network, rate limit), and the run ended early.
/// </summary>
public sealed record AutoMatchResult(int Matched, int NeedLook, string? Stopped, int Episodes = 0);

/// <summary>
/// Matches unmatched movies and shows to the provider without asking, but only when the answer is clear
/// (see <see cref="AutoMatchRules"/>). Anything already matched is left alone, so a manual choice is never
/// replaced. Unclear items stay unmatched for a person to decide.
/// </summary>
public sealed class AutoMatchService(MatchService movies, ShowService shows, EpisodeInfoService? episodes = null)
{
    /// <summary>A run looks at no more than this many titles, so one very large library cannot hammer the provider.</summary>
    public const int MaxSearchesPerRun = 300;

    /// <summary>Old matches get their genres filled in a few at a time, so a big library never floods the provider.</summary>
    public const int MaxGenreLookupsPerRun = 200;

    public async Task<AutoMatchResult> RunAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        return library.Kind == LibraryKind.TvShows
            ? await RunShowsAsync(library, cancellationToken)
            : await RunMoviesAsync(library, cancellationToken);
    }

    private async Task<AutoMatchResult> RunMoviesAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        var matched = 0;
        var needLook = 0;
        var searches = 0;
        var waiting = (await movies.ListItemsAsync(library, cancellationToken)).Where(i => i.Match is null).ToList();

        foreach (var item in waiting)
        {
            if (searches >= MaxSearchesPerRun)
            {
                needLook++;
                continue;
            }

            searches++;
            try
            {
                // A TMDB id in the movie's own NFO is exact, so no search is needed.
                if (item.LocalProviderId is not null
                    && await movies.ConfirmByProviderIdAsync(item.File, library, item.LocalProviderId, cancellationToken))
                {
                    matched++;
                    continue;
                }

                var ranked = await movies.SearchAsync(library, item.Title, item.Year, cancellationToken);
                if (AutoMatchRules.IsClear(ranked, item.Title, item.Year))
                {
                    await movies.ConfirmAsync(item.File, library, ranked[0].Candidate, cancellationToken);
                    matched++;
                }
                else
                {
                    needLook++;
                }
            }
            catch (MetadataProviderException ex)
            {
                return new AutoMatchResult(matched, waiting.Count - matched, ex.Message);
            }
        }

        return new AutoMatchResult(matched, needLook, await BackfillGenresAsync(library, cancellationToken));
    }

    /// <summary>Genres for matches made before genres were stored. Returns a safe stop message, or null.</summary>
    private async Task<string?> BackfillGenresAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        try
        {
            _ = library.Kind == LibraryKind.TvShows
                ? await shows.BackfillGenresAsync(library, MaxGenreLookupsPerRun, cancellationToken)
                : await movies.BackfillGenresAsync(library, MaxGenreLookupsPerRun, cancellationToken);
            return null;
        }
        catch (MetadataProviderException ex)
        {
            return ex.Message;
        }
    }

    private async Task<AutoMatchResult> RunShowsAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        var matched = 0;
        var needLook = 0;
        var searches = 0;
        var waiting = (await shows.ListShowsAsync(library, cancellationToken)).Where(g => g.Match is null).ToList();

        foreach (var group in waiting)
        {
            if (searches >= MaxSearchesPerRun)
            {
                needLook++;
                continue;
            }

            searches++;
            try
            {
                // The show's tvshow.nfo can name the TMDB id (exact) or give a better title and year to search with.
                var local = await shows.ReadLocalInfoAsync(library, group.ShowKey, cancellationToken);
                if (local?.TmdbId is not null && await shows.ConfirmByProviderIdAsync(library, group.ShowKey, local.TmdbId, cancellationToken))
                {
                    matched++;
                    continue;
                }

                var title = local?.Title ?? group.Title;
                var year = local?.Year ?? group.Year;
                var ranked = await shows.SearchAsync(library, title, year, cancellationToken);
                if (AutoMatchRules.IsClear(ranked, title, year))
                {
                    await shows.ConfirmAsync(library, group.ShowKey, ranked[0].Candidate, cancellationToken);
                    matched++;
                }
                else
                {
                    needLook++;
                }
            }
            catch (MetadataProviderException ex)
            {
                return new AutoMatchResult(matched, waiting.Count - matched, ex.Message);
            }
        }

        // Episode titles, summaries and stills for every matched show, including shows matched by hand earlier.
        var fetched = 0;
        if (episodes is not null)
        {
            try
            {
                fetched = (await episodes.SyncLibraryAsync(library, refresh: false, cancellationToken)).Episodes;
            }
            catch (MetadataProviderException ex)
            {
                return new AutoMatchResult(matched, needLook, ex.Message);
            }
        }

        return new AutoMatchResult(matched, needLook, await BackfillGenresAsync(library, cancellationToken), fetched);
    }
}
