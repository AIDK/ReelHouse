using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>Runs queued automatic matching runs one at a time, each in its own DI scope.</summary>
public sealed class AutoMatchBackgroundService(
    IServiceScopeFactory scopes,
    AutoMatchQueue queue,
    ILogger<AutoMatchBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var libraryId in queue.Reader.ReadAllAsync(stoppingToken))
        {
            queue.Begin(libraryId);
            var result = new AutoMatchResult(0, 0, "Automatic matching stopped unexpectedly.");
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var library = (await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().ListAsync(stoppingToken))
                    .FirstOrDefault(l => l.Id == libraryId);
                if (library is not null)
                {
                    result = await scope.ServiceProvider.GetRequiredService<AutoMatchService>().RunAsync(library, stoppingToken);
                }
                else
                {
                    result = new AutoMatchResult(0, 0, null);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                queue.End(libraryId, result);
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Automatic matching stopped unexpectedly.");
            }

            queue.End(libraryId, result);
        }
    }
}
