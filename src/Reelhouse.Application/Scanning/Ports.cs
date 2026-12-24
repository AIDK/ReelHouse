using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Scanning;

/// <summary>Files found by the filesystem scanner.</summary>
public sealed record DiscoveredFile(string FullPath, long SizeBytes, DateTime LastWriteUtc);

/// <summary>Library folder a scan runs against.</summary>
public sealed record ScanTarget(Guid LibraryId, string RootPath);

/// <summary>Looks up the folder for a library. Implemented in Infrastructure.</summary>
public interface IScanTargets
{
    Task<ScanTarget?> FindAsync(Guid libraryId, CancellationToken cancellationToken);
}

/// <summary>Enumerates candidate video files under a library root, skipping excluded and reparse-point folders.</summary>
public interface IScanFileSystem
{
    IAsyncEnumerable<DiscoveredFile> EnumerateVideoFilesAsync(string rootPath, CancellationToken cancellationToken);
}

public enum ProbeOutcomeKind
{
    Probed,
    Failed,
    Unavailable,
}

public sealed record ProbeOutcome(ProbeOutcomeKind Kind, ProbeResult? Result, string? Reason)
{
    public static ProbeOutcome Probed(ProbeResult result) => new(ProbeOutcomeKind.Probed, result, null);

    public static ProbeOutcome Failed(string reason) => new(ProbeOutcomeKind.Failed, null, reason);

    public static ProbeOutcome Unavailable(string reason) => new(ProbeOutcomeKind.Unavailable, null, reason);
}

/// <summary>Runs FFprobe on one file. Implemented in Infrastructure with an argument list only.</summary>
public interface IMediaProber
{
    Task<ProbeOutcome> ProbeAsync(string binDirectory, string fullPath, CancellationToken cancellationToken);
}

/// <summary>The user's configured FFmpeg folder, or null when not set.</summary>
public interface IFfmpegSettings
{
    Task<string?> GetBinDirectoryAsync(CancellationToken cancellationToken);
}

/// <summary>Snapshot of a stored file, used to decide what a scan must do.</summary>
public sealed record FileSnapshot(
    Guid Id,
    long SizeBytes,
    DateTime LastWriteUtc,
    FileStatus Status,
    ProbeStatus ProbeStatus,
    bool AudioCodecUnknown = false);

/// <summary>Persistence used by scans. Implemented in Infrastructure.</summary>
public interface IScanStore
{
    Task<ScanJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Jobs that are Queued or Running.</summary>
    Task<IReadOnlyList<ScanJob>> FindUnfinishedJobsAsync(CancellationToken cancellationToken);

    Task SaveJobAsync(ScanJob job, CancellationToken cancellationToken);

    /// <summary>Keyed by full path, case-insensitive.</summary>
    Task<Dictionary<string, FileSnapshot>> LoadFileIndexAsync(Guid libraryId, CancellationToken cancellationToken);

    Task<MediaFile?> FindFileAsync(Guid fileId, CancellationToken cancellationToken);

    /// <summary>Inserts new files and saves changes to existing ones. The list must not be retained after return.</summary>
    Task SaveFilesAsync(IReadOnlyList<MediaFile> files, CancellationToken cancellationToken);

    /// <summary>Marks the given paths Missing in a library. Returns how many records changed.</summary>
    Task<int> MarkMissingAsync(Guid libraryId, IReadOnlyList<string> paths, CancellationToken cancellationToken);
}

/// <summary>Hands queued scan jobs to the single background worker.</summary>
public interface IScanQueue
{
    ValueTask EnqueueAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Signals a running job to stop. Returns false when that job is not running here.</summary>
    bool RequestCancel(Guid jobId);
}
