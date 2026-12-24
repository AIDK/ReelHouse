namespace Reelhouse.Domain.Scanning;

/// <summary>
/// A video file found in a library folder. Identified by its full path. Records are never
/// hard-deleted: a file that disappears is marked Missing so history is kept.
/// </summary>
public sealed class MediaFile
{
    public const int MaxProbeErrorLength = 500;

    private MediaFile()
    {
        Path = string.Empty;
    }

    private MediaFile(Guid id, Guid libraryId, string path, long sizeBytes, DateTime lastWriteUtc, DateTime nowUtc)
    {
        Id = id;
        LibraryId = libraryId;
        Path = path;
        SizeBytes = sizeBytes;
        LastWriteUtc = lastWriteUtc;
        Status = FileStatus.Present;
        ProbeStatus = ProbeStatus.NotProbed;
        FirstSeenUtc = nowUtc;
        LastSeenUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    /// <summary>Normalised full path. Unique across all libraries.</summary>
    public string Path { get; private set; }

    public long SizeBytes { get; private set; }

    public DateTime LastWriteUtc { get; private set; }

    public FileStatus Status { get; private set; }

    public ProbeStatus ProbeStatus { get; private set; }

    public string? ProbeError { get; private set; }

    public string? Container { get; private set; }

    public double? DurationSeconds { get; private set; }

    public string? VideoCodec { get; private set; }

    public int AudioStreamCount { get; private set; }

    /// <summary>Codec of the first audio stream, for example aac or ac3. Null until the file has been probed with this field.</summary>
    public string? AudioCodec { get; private set; }

    public int SubtitleStreamCount { get; private set; }

    public DateTime FirstSeenUtc { get; private set; }

    public DateTime LastSeenUtc { get; private set; }

    public DateTime? ProbedUtc { get; private set; }

    public static MediaFile Discover(Guid id, Guid libraryId, string path, long sizeBytes, DateTime lastWriteUtc, DateTime nowUtc)
    {
        if (id == Guid.Empty || libraryId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("A media file path must be a full path.", nameof(path));
        }

        if (sizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));
        }

        return new MediaFile(id, libraryId, path, sizeBytes, lastWriteUtc, nowUtc);
    }

    /// <summary>True when the file has not been probed, or its size or write time changed since the last probe.</summary>
    public bool NeedsProbe(long sizeBytes, DateTime lastWriteUtc) =>
        ProbeStatus == ProbeStatus.NotProbed
        || HasChanged(sizeBytes, lastWriteUtc)
        || (ProbeStatus == ProbeStatus.Probed && AudioStreamCount > 0 && AudioCodec is null);

    /// <summary>Records that the file was seen in a scan. A change in size or write time resets the probe.</summary>
    public void Observe(long sizeBytes, DateTime lastWriteUtc, DateTime nowUtc)
    {
        if (HasChanged(sizeBytes, lastWriteUtc))
        {
            SizeBytes = sizeBytes;
            LastWriteUtc = lastWriteUtc;
            ProbeStatus = ProbeStatus.NotProbed;
            ProbeError = null;
        }

        Status = FileStatus.Present;
        LastSeenUtc = nowUtc;
    }

    public void MarkMissing()
    {
        Status = FileStatus.Missing;
    }

    public void ApplyProbe(ProbeResult result, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(result);

        Container = result.Container;
        DurationSeconds = result.DurationSeconds;
        VideoCodec = result.VideoCodec;
        AudioStreamCount = result.AudioStreamCount;
        AudioCodec = result.AudioCodec;
        SubtitleStreamCount = result.SubtitleStreamCount;
        ProbeStatus = ProbeStatus.Probed;
        ProbeError = null;
        ProbedUtc = nowUtc;
    }

    public void MarkProbeFailed(string reason, DateTime nowUtc)
    {
        ProbeStatus = ProbeStatus.ProbeFailed;
        ProbeError = reason.Length <= MaxProbeErrorLength ? reason : reason[..MaxProbeErrorLength];
        ProbedUtc = nowUtc;
    }

    private bool HasChanged(long sizeBytes, DateTime lastWriteUtc) =>
        sizeBytes != SizeBytes || lastWriteUtc != LastWriteUtc;
}
