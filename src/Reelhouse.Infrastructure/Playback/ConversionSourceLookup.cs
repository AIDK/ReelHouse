using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Conversion;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>Looks a file up in its own scope, because the conversion service lives as long as the app.</summary>
public sealed class ConversionSourceLookup(IServiceScopeFactory scopes) : IConversionSourceLookup
{
    public async Task<ConversionSource?> ResolveAsync(Guid fileId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var playable = await services.GetRequiredService<PlaybackService>().ResolveSourceAsync(fileId, cancellationToken);
        if (playable is null)
        {
            return null;
        }

        var file = await services.GetRequiredService<IMediaItemStore>().FindAsync(fileId, cancellationToken);
        if (file is null)
        {
            return null;
        }

        var bin = await services.GetRequiredService<IFfmpegSettings>().GetBinDirectoryAsync(cancellationToken);
        var max = await services.GetRequiredService<AudioCacheSettings>().GetMaxBytesAsync(cancellationToken);
        return new ConversionSource(
            file.Id,
            playable.FullPath,
            file.SizeBytes,
            file.LastWriteUtc,
            file.DurationSeconds,
            file.VideoCodec,
            bin,
            max);
    }
}
