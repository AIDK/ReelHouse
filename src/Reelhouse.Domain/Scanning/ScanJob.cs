namespace Reelhouse.Domain.Scanning;

/// <summary>One scan of one library. Status moves forward only; invalid moves throw.</summary>
public sealed class ScanJob
{
    public const int MaxErrorSummaryLength = 1000;

    private ScanJob()
    {
    }

    private ScanJob(Guid id, Guid libraryId, DateTime nowUtc)
    {
        Id = id;
        LibraryId = libraryId;
        Status = ScanStatus.Queued;
        CreatedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    public ScanStatus Status { get; private set; }

    public DateTime CreatedUtc { get; private set; }

    public DateTime? StartedUtc { get; private set; }

    public DateTime? FinishedUtc { get; private set; }

    public int FilesSeen { get; private set; }

    public int FilesAdded { get; private set; }

    public int FilesChanged { get; private set; }

    public int FilesMissing { get; private set; }

    public int FilesProbed { get; private set; }

    public int ProbeFailures { get; private set; }

    public string? ErrorSummary { get; private set; }

    public static ScanJob Create(Guid id, Guid libraryId, DateTime nowUtc)
    {
        if (id == Guid.Empty || libraryId == Guid.Empty)
        {
            throw new ArgumentException("Ids are required.");
        }

        return new ScanJob(id, libraryId, nowUtc);
    }

    public bool IsFinished => Status is ScanStatus.Completed or ScanStatus.Cancelled or ScanStatus.Failed or ScanStatus.Interrupted;

    public void Start(DateTime nowUtc)
    {
        RequireStatus(ScanStatus.Queued, "start");
        Status = ScanStatus.Running;
        StartedUtc = nowUtc;
    }

    public void RecordSeen() => FilesSeen++;

    public void RecordAdded() => FilesAdded++;

    public void RecordChanged() => FilesChanged++;

    public void RecordProbed(bool succeeded)
    {
        if (succeeded)
        {
            FilesProbed++;
        }
        else
        {
            ProbeFailures++;
        }
    }

    public void RecordMissing(int count) => FilesMissing += count;

    public void Complete(DateTime nowUtc)
    {
        RequireStatus(ScanStatus.Running, "complete");
        Status = ScanStatus.Completed;
        FinishedUtc = nowUtc;
    }

    public void Cancel(DateTime nowUtc)
    {
        if (Status is not (ScanStatus.Queued or ScanStatus.Running))
        {
            throw new InvalidOperationException($"A scan cannot be cancelled from {Status}.");
        }

        Status = ScanStatus.Cancelled;
        FinishedUtc = nowUtc;
    }

    public void Fail(string summary, DateTime nowUtc)
    {
        RequireStatus(ScanStatus.Running, "fail");
        Status = ScanStatus.Failed;
        ErrorSummary = Truncate(summary);
        FinishedUtc = nowUtc;
    }

    /// <summary>Used at startup for scans left Running by a stopped process.</summary>
    public void MarkInterrupted(DateTime nowUtc)
    {
        if (Status is not (ScanStatus.Queued or ScanStatus.Running)) { throw new InvalidOperationException($"A scan cannot be marked interrupted from {Status}."); }
        Status = ScanStatus.Interrupted;
        ErrorSummary = "The scan was stopped before it finished. Start a new scan to finish the library.";
        FinishedUtc = nowUtc;
    }

    private void RequireStatus(ScanStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new InvalidOperationException($"A scan cannot {action} from {Status}.");
        }
    }

    private static string Truncate(string value) =>
        value.Length <= MaxErrorSummaryLength ? value : value[..MaxErrorSummaryLength];
}
