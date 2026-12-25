using Reelhouse.Application.Artwork;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>What one episode sync did.</summary>
public sealed record EpisodeSyncResult(int Episodes, int Stills)
{
    public static readonly EpisodeSyncResult None = new(0, 0);

    public EpisodeSyncResult Plus(EpisodeSyncResult other) => new(Episodes + other.Episodes, Stills + other.Stills);
}

/// <summary>
/// Keeps episode titles, summaries and stills for matched shows. Only seasons that have episode files in the
/// library are looked up, a season is fetched once and then kept (so a rescan never replaces it), and a refresh
/// fetches again. A still that fails to download is tried again on the next run. Stored per show match, so
/// matching the show to something else replaces the old details.
/// </summary>
public sealed class EpisodeInfoService(
    IMetadataProvider provider,
    IEpisodeInfoStore store,
    ArtworkService artwork,
    ShowService shows,
    TimeProvider time)
{
    /// <summary>A run downloads no more than this many stills, so a long show cannot keep the app busy; the rest follow on the next run.</summary>
    public const int MaxStillsPerRun = 150;

    /// <summary>Every matched show in the library.</summary>
    public async Task<EpisodeSyncResult> SyncLibraryAsync(MediaLibrary library, bool refresh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var total = EpisodeSyncResult.None;
        var stills = 0;
        foreach (var group in await shows.ListShowsAsync(library, cancellationToken))
        {
            if (group.Match is null)
            {
                continue;
            }

            var result = await SyncShowAsync(library, group, refresh, MaxStillsPerRun - stills, cancellationToken);
            stills += result.Stills;
            total = total.Plus(result);
        }

        return total;
    }

    /// <summary>One show of the library, by its key. Does nothing when the show has no match.</summary>
    public async Task<EpisodeSyncResult> SyncShowAsync(MediaLibrary library, string showKey, bool refresh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var group = (await shows.ListShowsAsync(library, cancellationToken)).FirstOrDefault(g => g.ShowKey == showKey);
        return group?.Match is null
            ? EpisodeSyncResult.None
            : await SyncShowAsync(library, group, refresh, MaxStillsPerRun, cancellationToken);
    }

    /// <summary>The stored still of an episode, or null.</summary>
    public async Task<byte[]?> GetStillAsync(Guid episodeInfoId, CancellationToken cancellationToken)
    {
        var info = await store.FindByIdAsync(episodeInfoId, cancellationToken);
        return info?.StillFileName is { } fileName ? await artwork.ReadStillAsync(fileName, cancellationToken) : null;
    }

    /// <summary>Deletes the stored details and stills of a show, for example when its match is removed.</summary>
    public async Task RemoveForShowAsync(Guid showMatchId, CancellationToken cancellationToken)
    {
        var rows = await store.ListAsync(showMatchId, cancellationToken);
        await RemoveRowsAsync(rows, cancellationToken);
    }

    private async Task<EpisodeSyncResult> SyncShowAsync(MediaLibrary library, ShowGroup group, bool refresh, int stillBudget, CancellationToken cancellationToken)
    {
        var match = group.Match!;
        var rows = (await store.ListAsync(match.Id, cancellationToken)).ToList();

        // Details that came from a different show (the match was changed) are replaced.
        var stale = rows.Where(r => r.ProviderId != match.ProviderId).ToList();
        if (stale.Count > 0)
        {
            await RemoveRowsAsync(stale, cancellationToken);
            rows.RemoveAll(stale.Contains);
        }

        var inLibrary = (await shows.ListEpisodesAsync(library, group.ShowKey, cancellationToken))
            .Where(e => e.Season is not null && e.Episode is not null)
            .ToList();

        var now = time.GetUtcNow().UtcDateTime;
        var episodes = 0;
        foreach (var season in inLibrary.Select(e => e.Season!.Value).Distinct().OrderBy(s => s))
        {
            var known = rows.Where(r => r.Season == season).Select(r => r.Episode).ToHashSet();
            var missing = inLibrary.Any(e => e.Season == season && !known.Contains(e.Episode!.Value));
            if (!refresh && !missing)
            {
                continue;
            }

            var candidates = await provider.GetSeasonAsync(match.ProviderId, season, bypassCache: refresh, cancellationToken);
            if (candidates is null)
            {
                continue;
            }

            foreach (var candidate in candidates.GroupBy(c => c.Episode).Select(g => g.First()))
            {
                if (string.IsNullOrWhiteSpace(candidate.Title) || candidate.Episode < 0)
                {
                    continue;
                }

                var existing = rows.FirstOrDefault(r => r.Season == season && r.Episode == candidate.Episode);
                if (existing is null)
                {
                    existing = EpisodeInfo.Create(Guid.NewGuid(), match.Id, match.ProviderId, season, candidate.Episode, candidate.Title, candidate.Overview, candidate.AirDate, candidate.StillPath, now);
                    rows.Add(existing);
                }
                else
                {
                    var oldStill = existing.StillFileName;
                    existing.Update(candidate.Title, candidate.Overview, candidate.AirDate, candidate.StillPath, now);
                    if (oldStill is not null && existing.StillFileName is null)
                    {
                        await artwork.DeleteStillAsync(oldStill, cancellationToken);
                    }
                }

                await store.SaveAsync(existing, cancellationToken);
                episodes++;
            }
        }

        // Stills of episodes that are in the library and still have none; a failed download is retried next time.
        var stills = 0;
        foreach (var info in rows.Where(r => r.StillPath is not null && r.StillFileName is null).OrderBy(r => r.Season).ThenBy(r => r.Episode))
        {
            if (stills >= stillBudget || !inLibrary.Any(e => e.Season == info.Season && e.Episode == info.Episode))
            {
                continue;
            }

            try
            {
                var fileName = await artwork.StoreStillAsync(info.StillPath, cancellationToken);
                if (fileName is not null)
                {
                    info.SetStill(fileName);
                    await store.SaveAsync(info, cancellationToken);
                    stills++;
                }
            }
            catch (ArtworkException)
            {
                // One picture that cannot be fetched never stops the rest; it is tried again on the next run.
            }
        }

        return new EpisodeSyncResult(episodes, stills);
    }

    private async Task RemoveRowsAsync(IReadOnlyCollection<EpisodeInfo> rows, CancellationToken cancellationToken)
    {
        foreach (var row in rows.Where(r => r.StillFileName is not null))
        {
            await artwork.DeleteStillAsync(row.StillFileName!, cancellationToken);
        }

        if (rows.Count > 0)
        {
            await store.RemoveAsync(rows, cancellationToken);
        }
    }
}
