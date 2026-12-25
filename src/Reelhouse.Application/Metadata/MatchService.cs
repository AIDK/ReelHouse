using Reelhouse.Application.Artwork;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Metadata;

/// <summary>One media file as shown on the items page, with the title the user will see.</summary>
public sealed record LibraryItem(
    MediaFile File,
    string Title,
    int? Year,
    MetadataMatch? Match,
    bool Corrected,
    string ParsedTitle,
    int? ParsedYear,
    bool HasPoster);

/// <summary>The outcome of a confirm or refresh. ArtworkWarning is set when a picture could not be fetched.</summary>
public sealed record MatchChangeResult(bool Changed, string? ArtworkWarning);

/// <summary>
/// Match, correction and refresh rules for media files. Nothing is matched automatically: a match is
/// stored only after the user confirms a candidate. Display order: manual correction, then confirmed match,
/// then local NFO and filename (the NFO and filename part is done by the scan and the resolver).
/// </summary>
public sealed class MatchService(
    IMetadataProvider provider,
    IMetadataMatchStore matches,
    IMetadataOverrideStore corrections,
    IMediaItemStore items,
    ArtworkService artwork,
    TimeProvider time)
{
    public const string ProviderName = "tmdb";

    public async Task<IReadOnlyList<LibraryItem>> ListItemsAsync(MediaLibrary library, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var files = await items.ListAsync(library.Id, cancellationToken);
        var matchList = await matches.ListAsync(library.Id, cancellationToken);
        var correctionList = await corrections.ListAsync(library.Id, cancellationToken);
        var matchByFile = matchList.ToDictionary(m => m.MediaFileId);
        var correctionByFile = correctionList.ToDictionary(c => c.MediaFileId);
        var postersByMatch = await artwork.ListMatchIdsWithPosterAsync(library.Id, cancellationToken);
        var isTv = library.Kind == LibraryKind.TvShows;

        var rows = new List<LibraryItem>(files.Count);
        foreach (var file in files)
        {
            var parsed = FilenameParser.Parse(Path.GetRelativePath(library.RootPath, file.Path), isTv);
            matchByFile.TryGetValue(file.Id, out var match);
            correctionByFile.TryGetValue(file.Id, out var correction);

            var title = correction?.Title ?? match?.Title ?? parsed.Title;
            var year = correction?.Year ?? match?.Year ?? parsed.Year;
            var hasPoster = match is not null && postersByMatch.Contains(match.Id);
            rows.Add(new LibraryItem(file, title, year, match, correction is not null, parsed.Title, parsed.Year, hasPoster));
        }

        return rows;
    }

    /// <summary>
    /// Searches the provider and ranks the answers against the title and year given. If a year was given and
    /// nothing matched, it searches again without the year. Throws MetadataProviderException with a message
    /// that is safe to show.
    /// </summary>
    public async Task<IReadOnlyList<RankedCandidate>> SearchAsync(
        MediaLibrary library,
        string title,
        int? year,
        CancellationToken cancellationToken)
    {
        var kind = ToMetadataKind(library.Kind);
        var candidates = await provider.SearchAsync(kind, title, year, cancellationToken);
        if (candidates.Count == 0 && year is not null)
        {
            candidates = await provider.SearchAsync(kind, title, null, cancellationToken);
        }

        return CandidateRanker.Rank(candidates, title, year);
    }

    /// <summary>Stores the candidate the user picked as this file's match, replacing any earlier match.</summary>
    public async Task<MatchChangeResult> ConfirmAsync(MediaFile file, MediaLibrary library, MetadataCandidate candidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(candidate);

        var existing = await matches.FindAsync(file.Id, cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        var match = existing ?? MetadataMatch.Create(
            Guid.NewGuid(),
            file.Id,
            ProviderName,
            candidate.ProviderId,
            ToMediaKind(library.Kind),
            candidate.Title,
            candidate.Year,
            now,
            candidate.Overview);
        if (existing is not null)
        {
            existing.Confirm(candidate.ProviderId, ToMediaKind(library.Kind), candidate.Title, candidate.Year, now, candidate.Overview);
        }

        match.SetGenres(candidate.Genres);

        await matches.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, candidate.PosterPath, candidate.BackdropPath, cancellationToken);
        return new MatchChangeResult(true, warning);
    }

    /// <summary>Fetches the latest details for a confirmed match, bypassing the provider cache.</summary>
    /// <returns>Changed is false when the file has no match.</returns>
    public async Task<MatchChangeResult> RefreshAsync(MediaFile file, MediaLibrary library, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(library);

        var match = await matches.FindAsync(file.Id, cancellationToken);
        if (match is null)
        {
            return new MatchChangeResult(false, null);
        }

        var details = await provider.GetDetailsAsync(
            ToMetadataKind(library.Kind),
            match.ProviderId,
            bypassCache: true,
            cancellationToken)
            ?? throw new MetadataProviderException("The provider no longer has this title. The match was kept.");

        match.Refresh(details.Title, details.Year, time.GetUtcNow().UtcDateTime, details.Overview);
        match.SetGenres(details.Genres);
        await matches.SaveAsync(match, cancellationToken);
        var warning = await artwork.FetchForMatchAsync(match.Id, details.PosterPath, details.BackdropPath, cancellationToken);
        return new MatchChangeResult(true, warning);
    }

    /// <summary>
    /// Fills in genres for matches made before genres were stored. At most maxLookups provider calls per run;
    /// the provider cache keeps repeats cheap. A title the provider no longer has is skipped.
    /// </summary>
    public async Task<int> BackfillGenresAsync(MediaLibrary library, int maxLookups, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);

        var filled = 0;
        var lookups = 0;
        foreach (var match in (await matches.ListAsync(library.Id, cancellationToken)).Where(m => m.Genres is null))
        {
            if (lookups++ >= maxLookups)
            {
                break;
            }

            var details = await provider.GetDetailsAsync(ToMetadataKind(library.Kind), match.ProviderId, bypassCache: false, cancellationToken);
            if (details?.Genres is null)
            {
                continue;
            }

            match.SetGenres(details.Genres);
            await matches.SaveAsync(match, cancellationToken);
            filled++;
        }

        return filled;
    }

    /// <summary>Hides a matched movie from the browse lists, or shows it again. False when the file has no match.</summary>
    public async Task<bool> SetHiddenAsync(Guid mediaFileId, bool hidden, CancellationToken cancellationToken)
    {
        var match = await matches.FindAsync(mediaFileId, cancellationToken);
        if (match is null)
        {
            return false;
        }

        match.SetHidden(hidden);
        await matches.SaveAsync(match, cancellationToken);
        return true;
    }

    /// <summary>Removes the match and its stored thumbnails.</summary>
    public async Task<bool> UnmatchAsync(Guid mediaFileId, CancellationToken cancellationToken)
    {
        var match = await matches.FindAsync(mediaFileId, cancellationToken);
        if (match is null)
        {
            return false;
        }

        await artwork.RemoveForMatchAsync(match.Id, cancellationToken);
        return await matches.RemoveAsync(mediaFileId, cancellationToken);
    }

    /// <summary>Saves a manual correction. All fields empty removes the correction.</summary>
    public async Task SaveCorrectionAsync(
        Guid mediaFileId,
        string? title,
        int? year,
        int? season,
        int? episode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title) && year is null && season is null && episode is null)
        {
            await corrections.RemoveAsync(mediaFileId, cancellationToken);
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var existing = await corrections.FindAsync(mediaFileId, cancellationToken);
        var saved = existing ?? MetadataOverride.Create(Guid.NewGuid(), mediaFileId, title, year, season, episode, now);
        if (existing is not null)
        {
            existing.Update(title, year, season, episode, now);
        }

        await corrections.SaveAsync(saved, cancellationToken);
    }

    public Task<bool> ClearCorrectionAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        corrections.RemoveAsync(mediaFileId, cancellationToken);

    public Task<MediaFile?> FindFileAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
        items.FindAsync(mediaFileId, cancellationToken);

    private static MetadataKind ToMetadataKind(LibraryKind kind) =>
        kind == LibraryKind.TvShows ? MetadataKind.TvShow : MetadataKind.Movie;

    private static MediaKind ToMediaKind(LibraryKind kind) =>
        kind == LibraryKind.TvShows ? MediaKind.TvShow : MediaKind.Movie;
}
