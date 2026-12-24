namespace Reelhouse.Domain.Scanning;

public enum FileStatus
{
    Present = 1,
    Missing = 2,
}

public enum ProbeStatus
{
    NotProbed = 0,
    Probed = 1,
    ProbeFailed = 2,
}

public enum ScanStatus
{
    Queued = 0,
    Running = 1,
    Completed = 2,
    Cancelled = 3,
    Failed = 4,
    Interrupted = 5,
}
