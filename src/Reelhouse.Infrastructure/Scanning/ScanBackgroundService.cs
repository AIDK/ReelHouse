using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>Runs queued scans one at a time, each in its own DI scope. Scans left unfinished by a stopped process are marked Interrupted at startup.</summary>
public sealed class ScanBackgroundService(
    IServiceScopeFactory scopes,
    ScanQueue queue,
    AutoMatchQueue autoMatch,
    ILogger<ScanBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var startup = scopes.CreateAsyncScope();
            await startup.ServiceProvider.GetRequiredService<ScanService>().RecoverInterruptedAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not mark interrupted scans at startup.");
        }

        await foreach (var jobId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await RunOneAsync(jobId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "A scan job stopped unexpectedly.");
            }
        }
    }

    private async Task RunOneAsync(Guid jobId, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<IScanStore>();
        var job = await store.FindJobAsync(jobId, stoppingToken);
        if (job is null || job.Status != ScanStatus.Queued)
        {
            return;
        }

        var target = await services.GetRequiredService<IScanTargets>().FindAsync(job.LibraryId, stoppingToken);
        if (target is null)
        {
            job.Cancel(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            await store.SaveJobAsync(job, stoppingToken);
            return;
        }

        using var stopRequest = queue.Begin(jobId);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, stopRequest.Token);
        try
        {
            await services.GetRequiredService<ScanRunner>().RunAsync(jobId, target, linked.Token);

            // New files are matched automatically where the answer is clear; the rest wait for a person.
            autoMatch.Enqueue(job.LibraryId);
        }
        finally
        {
            queue.End(jobId);
        }
    }
}
