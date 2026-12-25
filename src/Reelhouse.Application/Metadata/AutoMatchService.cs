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

        return new AutoMatchResult(matched, needLook, null);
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
                var ranked = await shows.SearchAsync(library, group.Title, group.Year, cancellationToken);
                if (AutoMatchRules.IsClear(ranked, group.Title, group.Year))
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

        return new AutoMatchResult(matched, needLook, null, fetched);
    }
}
