using Reelhouse.Application.Artwork;

namespace Reelhouse.Web;

/// <summary>
/// Runs "refresh all artwork" in the background so it carries on when the administrator leaves the page. Only one run
/// happens at a time, and the page reads the progress from here.
/// </summary>
public sealed class ArtworkRefreshRunner(IServiceScopeFactory scopes, ILogger<ArtworkRefreshRunner> logger)
{
    private readonly object _gate = new();
    private ArtworkRefreshProgress _progress = new(false, 0, 0, 0, null, null);

    public ArtworkRefreshProgress Progress
    {
        get
        {
            lock (_gate)
            {
                return _progress;
            }
        }
    }

    /// <summary>Starts a run. Returns false when one is already going.</summary>
    public bool TryStart()
    {
        lock (_gate)
        {
            if (_progress.Running)
            {
                return false;
            }

            _progress = new ArtworkRefreshProgress(true, 0, 0, 0, null, null);
        }

        _ = Task.Run(RunAsync);
        return true;
    }

    private async Task RunAsync()
    {
        try
        {
            using var scope = scopes.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ArtworkRefreshService>();
            await service.RunAsync(
                p =>
                {
                    lock (_gate)
                    {
                        _progress = p;
                    }
                },
                CancellationToken.None);
        }
#pragma warning disable CA1031 // A background run must report any failure instead of crashing the host.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Refreshing artwork failed.");
            lock (_gate)
            {
                _progress = _progress with { Running = false, LastProblem = "The refresh stopped unexpectedly. See the log.", FinishedUtc = DateTime.UtcNow };
            }
        }
    }
}
