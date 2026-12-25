namespace Reelhouse.Application.Removal;

/// <summary>What deleting one video file (and the files stored beside it) did. Messages are safe to show: no paths.</summary>
public sealed record FileRemoval(bool Success, bool AlreadyGone, int SidecarsDeleted, string? Problem)
{
    public static FileRemoval Failed(string problem) => new(false, false, 0, problem);
}

/// <summary>
/// Deletes media from disk. Implemented in Infrastructure, which must refuse anything outside the library
/// folder, anything reached through a link, and the library folder itself.
/// </summary>
public interface IMediaFileRemover
{
    /// <summary>
    /// Deletes the video file, the subtitle, artwork and info files named after it, and then any folders left
    /// empty (never the library folder).
    /// </summary>
    FileRemoval Delete(string libraryRoot, string videoPath);
}

/// <summary>Removes the database records of deleted files. Implemented in Infrastructure.</summary>
public interface IMediaRemovalStore
{
    /// <summary>
    /// Removes the files' records together with their matches, corrections and every account's watch progress,
    /// in one save. Artwork files are removed by the caller first.
    /// </summary>
    Task RemoveRecordsAsync(IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken);
}

/// <summary>What a removal did. Removed counts video files deleted from disk; Failed those that could not be.</summary>
public sealed record RemovalResult(int Removed, int Failed, int SidecarsDeleted, string? Problem)
{
    public bool Complete => Failed == 0;

    public static RemovalResult NotFound { get; } = new(0, 0, 0, "That item was not found.");
}
