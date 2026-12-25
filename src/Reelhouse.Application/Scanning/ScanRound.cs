namespace Reelhouse.Application.Scanning;

/// <summary>
/// One scheduled pass over the libraries: scans them one after another, waiting for each scan to finish because
/// only one scan may run at a time. A scan that someone started by hand is waited for, not duplicated.
/// </summary>
public static class ScanRound
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    /// <summary>Gives up on a library after waiting this long for the scanner to become free.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromHours(6);

    /// <returns>How many scans were started.</returns>
    public static async Task<int> RunAsync(
        IReadOnlyList<Guid> libraryIds,
        Func<Guid, CancellationToken, Task<ScanStartResult>> start,
        Func<CancellationToken, Task<bool>> anyUnfinished,
        Func<TimeSpan, CancellationToken, Task> delay,
        CancellationToken cancellationToken)
    {
        var started = 0;
        foreach (var libraryId in libraryIds)
        {
            var waited = TimeSpan.Zero;
            while (true)
            {
                var result = await start(libraryId, cancellationToken);
                if (result.Kind == ScanStartKind.Started)
                {
                    started++;
                    break;
                }

                if (result.Kind == ScanStartKind.LibraryNotFound || waited >= MaxWait)
                {
                    break;
                }

                await delay(PollInterval, cancellationToken);
                waited += PollInterval;
            }

            // Let this scan finish before the next library starts.
            var finishWait = TimeSpan.Zero;
            while (await anyUnfinished(cancellationToken) && finishWait < MaxWait)
            {
                await delay(PollInterval, cancellationToken);
                finishWait += PollInterval;
            }
        }

        return started;
    }
}
