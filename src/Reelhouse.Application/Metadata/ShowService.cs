using Reelhouse.Application.Artwork;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Metadata;

/// <summary>One show found in a TV library: the episode files that share a show title, and its match if there is one.</summary>
public sealed record ShowGroup(
    string ShowKey,
    string Title,
    int? Year,
    int EpisodeCount,
    int SeasonCount,
    ShowMatch? Match,
    bool HasPoster,
    bool HasBackdrop = false);

/// <summary>A show group with its episode files, read in one pass over the library.</summary>
public sealed record ShowWithEpisodes(ShowGroup Group, IReadOnlyList<EpisodeEntry> Episodes);

/// <summary>One episode file of a show, with the numbers and title read from its name or the user's correction. No file path.</summary>
/// <remarks>Overview, InfoId and HasStill come from the provider's episode details when the show is matched and they were fetched.</remarks>
public sealed record EpisodeEntry(int? Season, int? Episode, int? EpisodeEnd, string? Title, Guid FileId = default, string? Overview = null, Guid? InfoId = null, bool HasStill = false, DateTime FirstSeenUtc = default);

/// <summary>
/// Per-show matching for TV libraries. Episode files are grouped by the normalised show title read from the
/// file name (or the user's correction), and one confirmed match covers the whole group. Nothing is matched
/// automatically, and the files are never changed.
/// </summary>
public sealed class ShowService(
    IMetadataProvider provider,
    MatchService matching,
    IShowMatchStore shows,
    IMetadataOverrideStore corrections,
    IMediaItemStore items,
    ArtworkService artwork,
    TimeProvider time,
    ILocalMetadataSource? localMetadata = null)
{
    public async Task<IReadOnlyList<ShowGroup>> ListShowsAsync(MediaLibrary library, CancellationToken cancellationToken) =>
        (await ListShowsWithEpisodesAsync(library, cancellationToken)).Select(s => s.Group).ToList();

    /// <summary>Every show in the library with its episodes in season and episode order.</summary>
    public async Task<IReadOnlyList<ShowWithEpisodes>> ListShowsWithEpisodesAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var matchByKey = (await shows.ListAsync(library.Id, cancellationToken)).ToDictionary(m => m.ShowKey);
        var postersByMatch = await artwork.ListMatchIdsWithPosterAsync(library.Id, cancellationToken);
        var backdropsByMatch = await artwork.ListMatchIdsWithBackdropAsync(library.Id, cancellationToken);

        var groups = new Dictionary<string, GroupBuilder>();
        var entries = await ReadEntriesAsync(library, cancellationToken);
        var entriesByKey = entries.ToLookup(e => e.Key);
        foreach (var entry in entries)
        {
            if (!groups.TryGetValue(entry.Key, out var group))
            {
                group = new GroupBuilder(entry.ShowTitle);
                groups[entry.Key] = group;
            }

            group.Add(entry.Year, entry.Season);
        }

        return groups
            .Select(pair =>
            {
                matchByKey.TryGetValue(pair.Key, out var match);
                var builder = pair.Value;
                var hasPoster = match is not null && postersByMatch.Contains(match.Id);
                var hasBackdrop = match is not null && backdropsByMatch.Contains(match.Id);
                var group = new ShowGroup(pair.Key, builder.Title, builder.Year, builder.EpisodeCount, builder.SeasonCount, match, hasPoster, hasBackdrop);
                return new ShowWithEpisodes(group, InOrder(entriesByKey[pair.Key]).Select(ToEpisode).ToList());
            })
            .OrderBy(s => s.Group.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The episode files of one show, in season and episode order. Files without numbers come last.</summary>
    public async Task<IReadOnlyList<EpisodeEntry>> ListEpisodesAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var entries = await ReadEntriesAsync(library, cancellationToken);
        return InOrder(entries.Where(e => e.Key == showKey)).Select(ToEpisode).ToList();
    }

    /// <summary>The episode file that follows the given one in its show, or null for the last episode or an unknown file.</summary>
    public async Task<Guid?> FindNextEpisodeAsync(MediaLibrary library, Guid fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var entries = await ReadEntriesAsync(library, cancellationToken);
        var current = entries.FirstOrDefault(e => e.FileId == fileId);
        if (current is null)
        {
            return null;
        }

        var ordered = InOrder(entries.Where(e => e.Key == current.Key)).Select(e => e.FileId).ToList();
        var index = ordered.IndexOf(fileId);
        return index >= 0 && index + 1 < ordered.Count ? ordered[index + 1] : null;
    }

    private static IEnumerable<Entry> InOrder(IEnumerable<Entry> entries) => entries
        .OrderBy(e => e.Season ?? int.MaxValue)
        .ThenBy(e => e.Episode ?? int.MaxValue)
        .ThenBy(e => e.EpisodeTitle, StringComparer.OrdinalIgnoreCase);

    private static EpisodeEntry ToEpisode(Entry e) =>
        new(e.Season, e.Episode, e.EpisodeEnd, e.EpisodeTitle, e.FileId, FirstSeenUtc: e.FirstSeenUtc);

    private sealed record Entry(
        string Key,
        string ShowTitle,
        int? Year,
        int? Season,
        int? Episode,
        int? EpisodeEnd,
        string? EpisodeTitle,
        Guid FileId,
        DateTime FirstSeenUtc);

    private async Task<List<Entry>> ReadEntriesAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        var files = await items.ListAsync(library.Id, cancellationToken);
        var correctionByFile = (await corrections.ListAsync(library.Id, cancellationToken)).ToDictionary(c => c.MediaFileId);

        var entries = new List<Entry>(files.Count);
        foreach (var file in files)
        {
            if (file.Status != FileStatus.Present)
            {
                continue;
            }

            var parsed = FilenameParser.Parse(Path.GetRelativePath(library.RootPath, file.Path), isTvLibrary: true);
            correctionByFile.TryGetValue(file.Id, out var correction);

            var title = string.IsNullOrWhiteSpace(correction?.Title) ? parsed.Title : correction!.Title!.Trim();
            var key = ShowMatch.NormalizeKey(title);
            if (key.Length == 0)
            {
                continue;
            }

            entries.Add(new Entry(
                key,
                title,
                correction?.Year ?? parsed.Year,
                correction?.Season ?? parsed.Season,
                correction?.Episode ?? parsed.Episode,
                parsed.EpisodeEnd,
                parsed.EpisodeTitle,
                file.Id,
                file.FirstSeenUtc));
        }

        return entries;
    }

    /// <summary>Searches the provider for a show. See MatchService.SearchAsync.</summary>
    public Task<IReadOnlyList<RankedCandidate>> SearchAsync(MediaLibrary library, string title, int? year, CancellationToken cancellationToken) =>
        matching.SearchAsync(library, title, year, cancellationToken);

    /// <summary>Stores the candidate the user picked as the match for a show, replacing any earlier match.</summary>
    public async Task<MatchChangeResult> ConfirmAsync(MediaLibrary library, string showKey, MetadataCandidate candidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(candidate);
        RequireTvLibrary(library);

        var existing = await shows.FindAsync(library.Id, showKey, cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        var match = existing ?? ShowMatch.Create(
            Guid.NewGuid(),
            library.Id,
            showKey,
            MatchService.ProviderName,
            candidate.ProviderId,
            candidate.Title,
            candidate.Year,
            candidate.Overview,
            now);
        if (existing is not null)
        {
            existing.Confirm(candidate.ProviderId, candidate.Title, candidate.Year, candidate.Overview, now);
        }

        match.SetGenres(candidate.Genres);

        // A search result has no rating or status; ask for the details. A match works without them, so a
        // provider problem here does not stop it, and the Maintenance refresh can fill them in later.
        var details = candidate.Rating is null ? await TryGetDetailsAsync(candidate.ProviderId, cancellationToken) : candidate;
        match.SetRatingAndStatus(details?.Rating, details?.Status);

        await shows.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, candidate.PosterPath, candidate.BackdropPath, cancellationToken);
        await UseLocalArtworkAsync(library, showKey, match.Id, cancellationToken);
        return new MatchChangeResult(true, warning);
    }

    /// <summary>
    /// Matches a show to the provider show with this id (for example from the TMDB id in its tvshow.nfo).
    /// False when the provider has no such show. Throws MetadataProviderException when the provider cannot be used.
    /// </summary>
    public async Task<bool> ConfirmByProviderIdAsync(MediaLibrary library, string showKey, string providerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var details = await provider.GetDetailsAsync(MetadataKind.TvShow, providerId, bypassCache: false, cancellationToken);
        if (details is null)
        {
            return false;
        }

        await ConfirmAsync(library, showKey, details, cancellationToken);
        return true;
    }

    /// <summary>What the show's own tvshow.nfo says (title, year, TMDB id), or null when there is none.</summary>
    public async Task<LocalMetadata?> ReadLocalInfoAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        if (localMetadata is null)
        {
            return null;
        }

        var path = await FirstFilePathAsync(library, showKey, cancellationToken);
        return path is null ? null : await localMetadata.ReadShowAsync(library.RootPath, path, cancellationToken);
    }

    private async Task UseLocalArtworkAsync(MediaLibrary library, string showKey, Guid matchId, CancellationToken cancellationToken)
    {
        var path = await FirstFilePathAsync(library, showKey, cancellationToken);
        if (path is not null)
        {
            await matching.UseLocalArtworkAsync(matchId, library.RootPath, path, isShow: true, cancellationToken);
        }
    }

    private async Task<string?> FirstFilePathAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        var fileId = (await ReadEntriesAsync(library, cancellationToken)).FirstOrDefault(e => e.Key == showKey)?.FileId;
        return fileId is null ? null : (await items.FindAsync(fileId.Value, cancellationToken))?.Path;
    }

    /// <summary>Fetches the latest details for a matched show, bypassing the provider cache.</summary>
    /// <returns>Changed is false when the show has no match.</returns>
    public async Task<MatchChangeResult> RefreshAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        RequireTvLibrary(library);

        var match = await shows.FindAsync(library.Id, showKey, cancellationToken);
        if (match is null)
        {
            return new MatchChangeResult(false, null);
        }

        var details = await provider.GetDetailsAsync(MetadataKind.TvShow, match.ProviderId, bypassCache: true, cancellationToken)
            ?? throw new MetadataProviderException("The provider no longer has this show. The match was kept.");

        match.Refresh(details.Title, details.Year, details.Overview, time.GetUtcNow().UtcDateTime);
        match.SetGenres(details.Genres);
        match.SetRatingAndStatus(details.Rating, details.Status);
        await shows.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, details.PosterPath, details.BackdropPath, cancellationToken);
        await UseLocalArtworkAsync(library, showKey, match.Id, cancellationToken);
        return new MatchChangeResult(true, warning);
    }

    private async Task<MetadataCandidate?> TryGetDetailsAsync(string providerId, CancellationToken cancellationToken)
    {
        try
        {
            var details = await provider.GetDetailsAsync(MetadataKind.TvShow, providerId, bypassCache: false, cancellationToken);

            // A reply cached before ratings and status were read lacks them: ask the service again.
            return details is { Rating: null } or { Status: null }
                ? await provider.GetDetailsAsync(MetadataKind.TvShow, providerId, bypassCache: true, cancellationToken)
                : details;
        }
        catch (MetadataProviderException)
        {
            return null;
        }
    }

    /// <summary>Fills in genres for shows matched before genres were stored. See MatchService.BackfillGenresAsync.</summary>
    public async Task<int> BackfillGenresAsync(MediaLibrary library, int maxLookups, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        RequireTvLibrary(library);

        var filled = 0;
        var lookups = 0;
        foreach (var match in (await shows.ListAsync(library.Id, cancellationToken)).Where(m => m.Genres is null))
        {
            if (lookups++ >= maxLookups)
            {
                break;
            }

            var details = await provider.GetDetailsAsync(MetadataKind.TvShow, match.ProviderId, bypassCache: false, cancellationToken);
            if (details?.Genres is null)
            {
                continue;
            }

            match.SetGenres(details.Genres);
            await shows.SaveAsync(match, cancellationToken);
            filled++;
        }

        return filled;
    }

    /// <summary>Hides a matched show from the browse lists, or shows it again. False when the show has no match.</summary>
    public async Task<bool> SetHiddenAsync(MediaLibrary library, string showKey, bool hidden, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var match = await shows.FindAsync(library.Id, showKey, cancellationToken);
        if (match is null)
        {
            return false;
        }

        match.SetHidden(hidden);
        await shows.SaveAsync(match, cancellationToken);
        return true;
    }

    /// <summary>Removes the match and its stored thumbnails.</summary>
    public async Task<bool> UnmatchAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var match = await shows.FindAsync(library.Id, showKey, cancellationToken);
        if (match is null)
        {
            return false;
        }

        await artwork.RemoveForMatchAsync(match.Id, cancellationToken);
        return await shows.RemoveAsync(match.Id, cancellationToken);
    }

    private static void RequireTvLibrary(MediaLibrary library)
    {
        if (library.Kind != LibraryKind.TvShows)
        {
            throw new InvalidOperationException("Show matches belong to TV libraries.");
        }
    }

    private sealed class GroupBuilder(string title)
    {
        private readonly HashSet<int> _seasons = [];

        public string Title { get; } = title;

        public int? Year { get; private set; }

        public int EpisodeCount { get; private set; }

        public int SeasonCount => _seasons.Count;

        public void Add(int? year, int? season)
        {
            EpisodeCount++;
            Year ??= year;
            if (season is int value)
            {
                _seasons.Add(value);
            }
        }
    }
}
