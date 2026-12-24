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
    bool HasPoster);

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
    TimeProvider time)
{
    public async Task<IReadOnlyList<ShowGroup>> ListShowsAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var files = await items.ListAsync(library.Id, cancellationToken);
        var correctionByFile = (await corrections.ListAsync(library.Id, cancellationToken)).ToDictionary(c => c.MediaFileId);
        var matchByKey = (await shows.ListAsync(library.Id, cancellationToken)).ToDictionary(m => m.ShowKey);
        var postersByMatch = await artwork.ListMatchIdsWithPosterAsync(library.Id, cancellationToken);

        var groups = new Dictionary<string, GroupBuilder>();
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

            if (!groups.TryGetValue(key, out var group))
            {
                group = new GroupBuilder(title);
                groups[key] = group;
            }

            group.Add(correction?.Year ?? parsed.Year, correction?.Season ?? parsed.Season);
        }

        return groups
            .Select(pair =>
            {
                matchByKey.TryGetValue(pair.Key, out var match);
                var builder = pair.Value;
                var hasPoster = match is not null && postersByMatch.Contains(match.Id);
                return new ShowGroup(pair.Key, builder.Title, builder.Year, builder.EpisodeCount, builder.SeasonCount, match, hasPoster);
            })
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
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

        await shows.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, candidate.PosterPath, candidate.BackdropPath, cancellationToken);
        return new MatchChangeResult(true, warning);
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
        await shows.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, details.PosterPath, details.BackdropPath, cancellationToken);
        return new MatchChangeResult(true, warning);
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
