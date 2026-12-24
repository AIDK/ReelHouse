using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Scanning;

public enum ScanStartKind
{
    Started,
    LibraryNotFound,
    AlreadyScanning,
}

public sealed record ScanStartResult(ScanStartKind Kind, Guid? JobId);

/// <summary>Starts, cancels and recovers scans. Only one scan may be unfinished at a time.</summary>
public sealed class ScanService
{
    private readonly IScanStore _store;
    private readonly IScanTargets _targets;
    private readonly IScanQueue _queue;
    private readonly TimeProvider _time;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public ScanService(IScanStore store, IScanTargets targets, IScanQueue queue, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _targets = targets ?? throw new ArgumentNullException(nameof(targets));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public async Task<ScanStartResult> StartAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var target = await _targets.FindAsync(libraryId, cancellationToken);
        if (target is null)
        {
            return new ScanStartResult(ScanStartKind.LibraryNotFound, null);
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            var unfinished = await _store.FindUnfinishedJobsAsync(cancellationToken);
            if (unfinished.Count > 0)
            {
                return new ScanStartResult(ScanStartKind.AlreadyScanning, null);
            }

            var job = ScanJob.Create(Guid.NewGuid(), libraryId, Now());
            await _store.SaveJobAsync(job, cancellationToken);
            await _queue.EnqueueAsync(job.Id, cancellationToken);
            return new ScanStartResult(ScanStartKind.Started, job.Id);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Cancels a queued job directly, or signals a running one to stop. Returns false when nothing can be cancelled.</summary>
    public async Task<bool> CancelAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await _store.FindJobAsync(jobId, cancellationToken);
        if (job is null || job.IsFinished)
        {
            return false;
        }

        if (job.Status == ScanStatus.Queued)
        {
            job.Cancel(Now());
            await _store.SaveJobAsync(job, cancellationToken);
            return true;
        }

        return _queue.RequestCancel(jobId);
    }

    /// <summary>At startup, scans left Queued or Running by a previous process cannot resume.</summary>
    public async Task RecoverInterruptedAsync(CancellationToken cancellationToken)
    {
        var unfinished = await _store.FindUnfinishedJobsAsync(cancellationToken);
        foreach (var job in unfinished)
        {
            job.MarkInterrupted(Now());
            await _store.SaveJobAsync(job, cancellationToken);
        }
    }

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;
}
