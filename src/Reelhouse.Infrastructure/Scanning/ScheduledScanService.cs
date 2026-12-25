using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>
/// Scans every library again every <see cref="ReelhouseOptions.ScanIntervalHours"/> hours (0 turns it off), so new
/// files show up without pressing Scan. The first pass waits a few minutes after start-up. It uses the same scan
/// queue as the Scan button, so everything shows on the Scans page and only one scan runs at a time.
/// </summary>
public sealed class ScheduledScanService(
    IServiceScopeFactory scopes,
    IOptions<ReelhouseOptions> options,
    ILogger<ScheduledScanService> logger) : BackgroundService
{
    public static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = options.Value.ScanIntervalHours;
        if (hours <= 0)
        {
            logger.LogInformation("Scheduled rescans are off.");
            return;
        }

        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(hours));
            do
            {
                await RunRoundAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task RunRoundAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var ids = (await services.GetRequiredService<ILibraryRepository>().ListAsync(stoppingToken)).Select(l => l.Id).ToList();
            var scans = services.GetRequiredService<ScanService>();
            var store = services.GetRequiredService<IScanStore>();
            var started = await ScanRound.RunAsync(
                ids,
                scans.StartAsync,
                async ct => (await store.FindUnfinishedJobsAsync(ct)).Count > 0,
                Task.Delay,
                stoppingToken);
            logger.LogInformation("Scheduled rescan finished: {Started} of {Libraries} libraries scanned.", started, ids.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A scheduled rescan failed. It will try again at the next interval.");
        }
    }
}
