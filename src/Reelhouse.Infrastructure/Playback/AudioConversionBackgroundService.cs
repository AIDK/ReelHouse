using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Reelhouse.Application.Playback.Conversion;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>Runs queued audio conversions one at a time. Half-finished files from an earlier run are removed at startup.</summary>
public sealed class AudioConversionBackgroundService(
    AudioConversionService conversions,
    IConversionCache cache,
    ILogger<AudioConversionBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            cache.CleanPartials();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not clean the audio conversion cache at startup.");
        }

        await conversions.RunQueueAsync(
            ex => logger.LogError(ex, "An audio conversion stopped unexpectedly."),
            stoppingToken);
    }
}
