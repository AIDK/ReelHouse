using Reelhouse.Application.Artwork;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Removal;

/// <summary>
/// The administrator's "remove": deletes the video files (and the subtitle, artwork and info files beside them)
/// from disk, then forgets everything stored about them. Only files whose deletion succeeded lose their records,
/// so a file that could not be deleted (for example because it is playing) stays listed and can be retried.
/// </summary>
public sealed class MediaRemovalService(
    IMediaItemStore items,
    IMediaFileRemover remover,
    IMediaRemovalStore store,
    IMetadataMatchStore matches,
    ArtworkService artwork,
    ShowService shows,
    EpisodeInfoService episodes)
{
    /// <summary>Removes one movie (or any single file) of the library.</summary>
    public async Task<RemovalResult> RemoveFileAsync(MediaLibrary library, Guid fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        return await RemoveFilesAsync(library, new[] { fileId }, cancellationToken);
    }

    /// <summary>Removes every episode file of a show, and then the show's match, episode details and pictures.</summary>
    public async Task<RemovalResult> RemoveShowAsync(MediaLibrary library, string showKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (library.Kind != LibraryKind.TvShows)
        {
            throw new InvalidOperationException("Shows belong to TV libraries.");
        }

        var group = (await shows.ListShowsAsync(library, cancellationToken)).FirstOrDefault(g => g.ShowKey == showKey);
        if (group is null)
        {
            return RemovalResult.NotFound;
        }

        var fileIds = (await shows.ListEpisodesAsync(library, showKey, cancellationToken)).Select(e => e.FileId).Distinct().ToList();
        var result = await RemoveFilesAsync(library, fileIds, cancellationToken);
        if (result.Complete && group.Match is not null)
        {
            await episodes.RemoveForShowAsync(group.Match.Id, cancellationToken);
            await shows.UnmatchAsync(library, showKey, cancellationToken);
        }

        return result;
    }

    private async Task<RemovalResult> RemoveFilesAsync(MediaLibrary library, IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        var deleted = new List<Guid>();
        var failed = 0;
        var sidecars = 0;
        string? problem = null;

        foreach (var fileId in fileIds)
        {
            var file = await items.FindAsync(fileId, cancellationToken);
            if (file is null || file.LibraryId != library.Id)
            {
                continue;
            }

            var outcome = remover.Delete(library.RootPath, file.Path);
            if (!outcome.Success)
            {
                failed++;
                problem ??= outcome.Problem;
                continue;
            }

            sidecars += outcome.SidecarsDeleted;
            deleted.Add(fileId);
        }

        foreach (var fileId in deleted)
        {
            var match = await matches.FindAsync(fileId, cancellationToken);
            if (match is not null)
            {
                await artwork.RemoveForMatchAsync(match.Id, cancellationToken);
            }
        }

        if (deleted.Count > 0)
        {
            await store.RemoveRecordsAsync(deleted, cancellationToken);
        }

        return new RemovalResult(deleted.Count, failed, sidecars, problem);
    }
}
