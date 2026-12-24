namespace Reelhouse.Application.Playback.Conversion;

public enum ConversionStatus
{
    /// <summary>No conversion exists or is running.</summary>
    None,
    Queued,
    Converting,
    Ready,
    Failed,
    /// <summary>The file is unknown, missing or outside its library.</summary>
    NotFound,
}

/// <summary>Where a conversion stands. The message never contains a file path.</summary>
public sealed record ConversionState(ConversionStatus Status, int Percent = 0, string? Message = null)
{
    public static readonly ConversionState None = new(ConversionStatus.None);
    public static readonly ConversionState NotFound = new(ConversionStatus.NotFound);
    public static readonly ConversionState Ready = new(ConversionStatus.Ready, 100);

    public bool IsActive => Status is ConversionStatus.Queued or ConversionStatus.Converting;
}

/// <summary>A source file and the settings a conversion needs. Resolved fresh for every request.</summary>
public sealed record ConversionSource(
    Guid FileId,
    string FullPath,
    long SizeBytes,
    DateTime LastWriteUtc,
    double? DurationSeconds,
    string? VideoCodec,
    string? FfmpegBinDirectory,
    long MaxCacheBytes);

/// <summary>One converted copy in the cache.</summary>
public sealed record CacheEntry(string Key, long SizeBytes, DateTime LastUsedUtc);

public sealed record FfmpegRunResult(bool Succeeded, string? Error)
{
    public static FfmpegRunResult Ok() => new(true, null);

    public static FfmpegRunResult Fail(string error) => new(false, error);
}

/// <summary>Resolves a file id to a source for conversion. Implemented in Infrastructure.</summary>
public interface IConversionSourceLookup
{
    Task<ConversionSource?> ResolveAsync(Guid fileId, CancellationToken cancellationToken);
}

/// <summary>The folder of converted copies. Keys are generated names; paths never come from a request.</summary>
public interface IConversionCache
{
    bool Exists(string key);

    /// <summary>The full path of a finished copy, or null. Marks the copy as just used.</summary>
    string? Open(string key);

    string NewTempPath(string key);

    /// <summary>Moves a finished temporary file into place as the copy for the key.</summary>
    void Commit(string tempPath, string key);

    void DiscardTemp(string tempPath);

    IReadOnlyList<CacheEntry> List();

    void Delete(string key);

    /// <summary>Deletes every finished copy. Originals are never touched.</summary>
    void Clear();

    long FreeBytes();

    /// <summary>Removes half-finished temporary files, for example after a crash.</summary>
    void CleanPartials();
}

/// <summary>Runs ffmpeg with an argument list. Implemented in Infrastructure.</summary>
public interface IFfmpegRunner
{
    Task<FfmpegRunResult> RunAsync(
        string binDirectory,
        IReadOnlyList<string> arguments,
        double? durationSeconds,
        TimeSpan timeout,
        Action<int> progress,
        CancellationToken cancellationToken);
}
