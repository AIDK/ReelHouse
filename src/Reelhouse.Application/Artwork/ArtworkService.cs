using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Artwork;

/// <summary>
/// Downloads and stores thumbnails for confirmed matches, and caches candidate posters. Only the provider's
/// image host is used, and a failure with one picture never breaks the match it belongs to.
/// </summary>
public sealed class ArtworkService(
    IImageSource images,
    IThumbnailMaker thumbnails,
    IArtworkFolder folder,
    IArtworkStore store,
    TimeProvider time)
{
    public const int PosterWidth = 780;
    public const int CandidateWidth = 300;
    public const int BackdropWidth = 1280;
    public const int StillWidth = 400;

    /// <summary>
    /// Fetches the poster and backdrop of a confirmed match. Returns a message for the user when something was
    /// not fetched, or null when all is well.
    /// </summary>
    public async Task<string?> FetchForMatchAsync(Guid metadataMatchId, string? posterPath, string? backdropPath, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        await FetchKindAsync(metadataMatchId, ArtworkKind.Poster, posterPath, ArtworkPaths.PosterSize, PosterWidth, problems, cancellationToken);
        await FetchKindAsync(metadataMatchId, ArtworkKind.Backdrop, backdropPath, ArtworkPaths.BackdropSize, BackdropWidth, problems, cancellationToken);
        return problems.Count == 0 ? null : string.Join(" ", problems);
    }

    /// <summary>
    /// Stores a picture found next to the media as the match's poster or backdrop, but only when the match has none
    /// yet (a picture from the provider always wins). Returns true when it was stored; a bad picture just returns false.
    /// </summary>
    public async Task<bool> StoreLocalAsync(Guid metadataMatchId, ArtworkKind kind, byte[] bytes, CancellationToken cancellationToken)
    {
        if ((await store.ListForMatchAsync(metadataMatchId, cancellationToken)).Any(r => r.Kind == kind))
        {
            return false;
        }

        try
        {
            var thumbnail = thumbnails.MakeJpeg(bytes, kind == ArtworkKind.Poster ? PosterWidth : BackdropWidth);
            var fileName = Guid.NewGuid().ToString("N") + ".jpg";
            await folder.WriteAsync(fileName, thumbnail, cancellationToken);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            await store.SaveAsync(ArtworkRecord.Create(Guid.NewGuid(), metadataMatchId, kind, fileName, hash, time.GetUtcNow().UtcDateTime), cancellationToken);
            return true;
        }
        catch (ArtworkException)
        {
            return false;
        }
    }

    /// <summary>
    /// Downloads an episode still and stores it as a thumbnail. Returns the generated file name, or null when the
    /// provider has no such picture or the path is not valid. Throws ArtworkException for other failures.
    /// </summary>
    public async Task<string?> StoreStillAsync(string? providerPath, CancellationToken cancellationToken)
    {
        if (!ArtworkPaths.IsValidProviderPath(providerPath))
        {
            return null;
        }

        var image = await images.DownloadAsync(providerPath!, ArtworkPaths.StillSize, cancellationToken);
        if (image is null)
        {
            return null;
        }

        var fileName = Guid.NewGuid().ToString("N") + ".jpg";
        await folder.WriteAsync(fileName, thumbnails.MakeJpeg(image.Bytes, StillWidth), cancellationToken);
        return fileName;
    }

    public Task<byte[]?> ReadStillAsync(string fileName, CancellationToken cancellationToken) =>
        ArtworkRecord.IsValidFileName(fileName) ? folder.ReadAsync(fileName, cancellationToken) : Task.FromResult<byte[]?>(null);

    public Task DeleteStillAsync(string fileName, CancellationToken cancellationToken) =>
        ArtworkRecord.IsValidFileName(fileName) ? folder.DeleteAsync(fileName, cancellationToken) : Task.CompletedTask;

    /// <summary>The stored thumbnail of a match, or null when there is none.</summary>
    public async Task<byte[]?> GetMatchArtAsync(Guid metadataMatchId, ArtworkKind kind, CancellationToken cancellationToken)
    {
        var records = await store.ListForMatchAsync(metadataMatchId, cancellationToken);
        var record = records.FirstOrDefault(r => r.Kind == kind);
        return record is null ? null : await folder.ReadAsync(record.FileName, cancellationToken);
    }

    /// <summary>
    /// The generated stand-in background for a title with no artwork. It is drawn once, written to the artwork folder
    /// and read from there afterwards, so it is never generated twice.
    /// </summary>
    public async Task<byte[]> GetFallbackAsync(Guid metadataMatchId, ArtworkKind kind, CancellationToken cancellationToken)
    {
        var name = FallbackArtwork.FileName(metadataMatchId, kind);
        var cached = await folder.ReadAsync(name, cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        var svg = FallbackArtwork.Render(metadataMatchId);
        await folder.WriteAsync(name, svg, cancellationToken);
        return svg;
    }

    /// <summary>Match ids in a library that have a stored poster.</summary>
    public Task<IReadOnlySet<Guid>> ListMatchIdsWithPosterAsync(Guid libraryId, CancellationToken cancellationToken) =>
        ListMatchIdsWithAsync(libraryId, ArtworkKind.Poster, cancellationToken);

    /// <summary>Match ids in a library that have a stored backdrop.</summary>
    public Task<IReadOnlySet<Guid>> ListMatchIdsWithBackdropAsync(Guid libraryId, CancellationToken cancellationToken) =>
        ListMatchIdsWithAsync(libraryId, ArtworkKind.Backdrop, cancellationToken);

    private async Task<IReadOnlySet<Guid>> ListMatchIdsWithAsync(Guid libraryId, ArtworkKind kind, CancellationToken cancellationToken)
    {
        var records = await store.ListForLibraryAsync(libraryId, cancellationToken);
        return records.Where(r => r.Kind == kind).Select(r => r.MetadataMatchId).ToHashSet();
    }

    /// <summary>Deletes the stored thumbnails of a match, for example when the match is removed.</summary>
    public async Task RemoveForMatchAsync(Guid metadataMatchId, CancellationToken cancellationToken)
    {
        foreach (var record in await store.ListForMatchAsync(metadataMatchId, cancellationToken))
        {
            await folder.DeleteAsync(record.FileName, cancellationToken);
            await store.RemoveAsync(record, cancellationToken);
        }
    }

    /// <summary>A poster thumbnail for the candidate list, cached by its path. Null when the path is not valid.</summary>
    public async Task<byte[]?> GetCandidatePosterAsync(string providerPath, CancellationToken cancellationToken)
    {
        if (!ArtworkPaths.IsValidProviderPath(providerPath))
        {
            return null;
        }

        var name = ArtworkPaths.CandidateFileName(providerPath);
        var cached = await folder.ReadAsync(name, cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        var image = await images.DownloadAsync(providerPath, ArtworkPaths.CandidateSize, cancellationToken);
        if (image is null)
        {
            return null;
        }

        var thumbnail = thumbnails.MakeJpeg(image.Bytes, CandidateWidth);
        await folder.WriteAsync(name, thumbnail, cancellationToken);
        return thumbnail;
    }

    private async Task FetchKindAsync(
        Guid metadataMatchId,
        ArtworkKind kind,
        string? providerPath,
        string size,
        int width,
        List<string> problems,
        CancellationToken cancellationToken)
    {
        if (!ArtworkPaths.IsValidProviderPath(providerPath))
        {
            return;
        }

        var hash = ArtworkPaths.SourceHash(providerPath!, size);
        var existing = (await store.ListForMatchAsync(metadataMatchId, cancellationToken)).FirstOrDefault(r => r.Kind == kind);
        if (existing is not null && existing.SourceHash == hash && await folder.ExistsAsync(existing.FileName, cancellationToken))
        {
            return;
        }

        try
        {
            var image = await images.DownloadAsync(providerPath!, size, cancellationToken);
            if (image is null)
            {
                problems.Add($"The {kind.ToString().ToLowerInvariant()} was not found on TMDB.");
                return;
            }

            var thumbnail = thumbnails.MakeJpeg(image.Bytes, width);
            var fileName = Guid.NewGuid().ToString("N") + ".jpg";
            await folder.WriteAsync(fileName, thumbnail, cancellationToken);

            var now = time.GetUtcNow().UtcDateTime;
            if (existing is null)
            {
                await store.SaveAsync(ArtworkRecord.Create(Guid.NewGuid(), metadataMatchId, kind, fileName, hash, now), cancellationToken);
                return;
            }

            var oldFile = existing.FileName;
            existing.Replace(fileName, hash, now);
            await store.SaveAsync(existing, cancellationToken);
            await folder.DeleteAsync(oldFile, cancellationToken);
        }
        catch (ArtworkException ex)
        {
            problems.Add(ex.Message);
        }
    }
}
