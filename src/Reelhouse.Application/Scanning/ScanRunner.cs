using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Scanning;

/// <summary>A scan stopped for a reason that is safe to show the user.</summary>
public sealed class ScanAbortedException : Exception
{
    public ScanAbortedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Runs one queued scan: enumerates the library, adds new files, re-probes changed ones, and marks
/// files that disappeared as Missing. Missing marks are applied only after a full enumeration.
/// </summary>
public sealed class ScanRunner
{
    public const int BatchSize = 200;

    private readonly IScanStore _store;
    private readonly IScanFileSystem _fileSystem;
    private readonly IMediaProber _prober;
    private readonly IFfmpegSettings _ffmpeg;
    private readonly TimeProvider _time;

    public ScanRunner(IScanStore store, IScanFileSystem fileSystem, IMediaProber prober, IFfmpegSettings ffmpeg, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _prober = prober ?? throw new ArgumentNullException(nameof(prober));
        _ffmpeg = ffmpeg ?? throw new ArgumentNullException(nameof(ffmpeg));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public async Task RunAsync(Guid jobId, ScanTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);

        var job = await _store.FindJobAsync(jobId, cancellationToken)
            ?? throw new InvalidOperationException("The scan job was not found.");

        // A job cancelled while queued is left as it is.
        if (job.Status != ScanStatus.Queued)
        {
            return;
        }

        job.Start(Now());
        await _store.SaveJobAsync(job, cancellationToken);

        var pending = new List<MediaFile>();
        try
        {
            await ScanLibraryAsync(job, target, pending, cancellationToken);
            job.Complete(Now());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            job.Cancel(Now());
        }
        catch (ScanAbortedException ex)
        {
            job.Fail(ex.Message, Now());
        }
        catch (DirectoryNotFoundException)
        {
            job.Fail("The library folder could not be found.", Now());
        }
        catch (Exception)
        {
            job.Fail("The scan stopped because of an unexpected error.", Now());
        }

        // Keep what was found even when the scan did not finish.
        await FlushAsync(job, pending, CancellationToken.None);
        await _store.SaveJobAsync(job, CancellationToken.None);
    }

    private async Task ScanLibraryAsync(ScanJob job, ScanTarget target, List<MediaFile> pending, CancellationToken cancellationToken)
    {
        var binDirectory = await _ffmpeg.GetBinDirectoryAsync(cancellationToken);
        var index = await _store.LoadFileIndexAsync(target.LibraryId, cancellationToken);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await foreach (var discovered in _fileSystem.EnumerateVideoFilesAsync(target.RootPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            seen.Add(discovered.FullPath);
            job.RecordSeen();

            await ProcessFileAsync(job, target, index, discovered, binDirectory, pending, cancellationToken);

            if (pending.Count >= BatchSize)
            {
                await FlushAsync(job, pending, cancellationToken);
            }
        }

        await FlushAsync(job, pending, cancellationToken);

        var missing = index
            .Where(entry => entry.Value.Status == FileStatus.Present && !seen.Contains(entry.Key))
            .Select(entry => entry.Key)
            .ToList();

        if (missing.Count > 0)
        {
            var changed = await _store.MarkMissingAsync(target.LibraryId, missing, cancellationToken);
            job.RecordMissing(changed);
        }
    }

    private async Task ProcessFileAsync(
        ScanJob job,
        ScanTarget target,
        IReadOnlyDictionary<string, FileSnapshot> index,
        DiscoveredFile discovered,
        string? binDirectory,
        List<MediaFile> pending,
        CancellationToken cancellationToken)
    {
        var now = Now();
        MediaFile file;

        if (!index.TryGetValue(discovered.FullPath, out var snapshot))
        {
            file = MediaFile.Discover(Guid.NewGuid(), target.LibraryId, discovered.FullPath, discovered.SizeBytes, discovered.LastWriteUtc, now);
            job.RecordAdded();
        }
        else if (IsUnchanged(snapshot, discovered))
        {
            return;
        }
        else
        {
            file = await _store.FindFileAsync(snapshot.Id, cancellationToken)
                ?? throw new InvalidOperationException("A stored media file was not found.");

            if (snapshot.SizeBytes != discovered.SizeBytes || snapshot.LastWriteUtc != discovered.LastWriteUtc)
            {
                job.RecordChanged();
            }

            file.Observe(discovered.SizeBytes, discovered.LastWriteUtc, now);
        }

        if (file.NeedsProbe(discovered.SizeBytes, discovered.LastWriteUtc) && binDirectory is not null)
        {
            var outcome = await _prober.ProbeAsync(binDirectory, discovered.FullPath, cancellationToken);
            switch (outcome.Kind)
            {
                case ProbeOutcomeKind.Probed:
                    file.ApplyProbe(outcome.Result ?? throw new InvalidOperationException("The probe returned no result."), now);
                    job.RecordProbed(true);
                    break;
                case ProbeOutcomeKind.Failed:
                    file.MarkProbeFailed(outcome.Reason ?? "The file could not be probed.", now);
                    job.RecordProbed(false);
                    break;
                default:
                    throw new ScanAbortedException("FFprobe could not be run. Check the FFmpeg folder in Settings.");
            }
        }

        pending.Add(file);
    }

    private async Task FlushAsync(ScanJob job, List<MediaFile> pending, CancellationToken cancellationToken)
    {
        if (pending.Count == 0)
        {
            return;
        }

        await _store.SaveFilesAsync(pending, cancellationToken);
        pending.Clear();
        await _store.SaveJobAsync(job, cancellationToken);
    }

    private static bool IsUnchanged(FileSnapshot snapshot, DiscoveredFile discovered) =>
        snapshot.Status == FileStatus.Present
        && snapshot.SizeBytes == discovered.SizeBytes
        && snapshot.LastWriteUtc == discovered.LastWriteUtc
        && snapshot.ProbeStatus != ProbeStatus.NotProbed
        // Files probed before audio codecs were recorded are probed once more.
        && !snapshot.AudioCodecUnknown;

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;
}
