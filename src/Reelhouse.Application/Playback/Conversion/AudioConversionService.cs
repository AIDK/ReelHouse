using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Reelhouse.Application.Playback.Conversion;

/// <summary>
/// Makes browser-friendly copies of files whose sound a browser cannot decode: the video is copied, the
/// first audio stream becomes AAC, and the copy goes into the cache folder. One conversion runs at a time,
/// the same file is never converted twice at once, and original files are only ever read.
/// </summary>
public sealed class AudioConversionService(
    IConversionSourceLookup lookup,
    IConversionCache cache,
    IFfmpegRunner runner,
    IAudioTrackLister tracks)
{
    public const string NoFfmpegMessage = "FFmpeg is not set up. An administrator can set the FFmpeg folder on the Settings page.";
    public const string NoSpaceMessage = "There is not enough free disk space to convert this file.";
    public const string FailedMessage = "This file's sound could not be converted.";
    public const string TooBigMessage = "The conversion cache limit is smaller than this file. An administrator can raise it on the Settings page.";

    private readonly Channel<Guid> _queue = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<Guid, ConversionState> _states = new();
    private readonly object _gate = new();

    public async Task<ConversionState> GetStateAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var source = await lookup.ResolveAsync(fileId, cancellationToken);
        if (source is null)
        {
            return ConversionState.NotFound;
        }

        if (cache.Exists(KeyFor(source)))
        {
            return ConversionState.Ready;
        }

        return _states.TryGetValue(fileId, out var state) && state.Status != ConversionStatus.Ready
            ? state
            : ConversionState.None;
    }

    /// <summary>Starts a conversion unless a copy exists or one is already waiting or running.</summary>
    public async Task<ConversionState> RequestAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var source = await lookup.ResolveAsync(fileId, cancellationToken);
        if (source is null)
        {
            return ConversionState.NotFound;
        }

        if (cache.Exists(KeyFor(source)))
        {
            return ConversionState.Ready;
        }

        lock (_gate)
        {
            if (_states.TryGetValue(fileId, out var existing) && existing.IsActive)
            {
                return existing;
            }

            var queued = new ConversionState(ConversionStatus.Queued);
            _states[fileId] = queued;
            _queue.Writer.TryWrite(fileId);
            return queued;
        }
    }

    /// <summary>The path of the converted copy for streaming, or null when none is ready.</summary>
    public async Task<string?> OpenReadyAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var source = await lookup.ResolveAsync(fileId, cancellationToken);
        return source is null ? null : cache.Open(KeyFor(source));
    }

    /// <summary>Runs queued conversions one by one until the host stops.</summary>
    public async Task RunQueueAsync(Action<Exception> onError, CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var fileId in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ConvertAsync(fileId, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    onError(ex);
                    _states[fileId] = new ConversionState(ConversionStatus.Failed, 0, FailedMessage);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
    }

    /// <summary>Converts one file now. Public so tests can drive it without the queue.</summary>
    public async Task ConvertAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var source = await lookup.ResolveAsync(fileId, cancellationToken);
        if (source is null)
        {
            _states.TryRemove(fileId, out _);
            return;
        }

        var key = KeyFor(source);
        if (cache.Exists(key))
        {
            _states[fileId] = ConversionState.Ready;
            return;
        }

        if (string.IsNullOrWhiteSpace(source.FfmpegBinDirectory))
        {
            Fail(fileId, NoFfmpegMessage);
            return;
        }

        // The video is copied unchanged, so the copy is about the source size plus the new audio track.
        var needed = ConversionRules.EstimateBytes(source.SizeBytes, source.DurationSeconds);
        if (needed > source.MaxCacheBytes)
        {
            Fail(fileId, TooBigMessage);
            return;
        }

        foreach (var oldKey in ConversionRules.SelectEvictions(cache.List(), needed, source.MaxCacheBytes, key))
        {
            cache.Delete(oldKey);
        }

        if (cache.FreeBytes() < needed + ConversionRules.FreeSpaceMargin)
        {
            Fail(fileId, NoSpaceMessage);
            return;
        }

        _states[fileId] = new ConversionState(ConversionStatus.Converting, 0);

        // Always the English track; otherwise the file's default track; otherwise the first.
        var audioOrdinal = AudioTrackSelector.Choose(
            await tracks.ListAsync(source.FfmpegBinDirectory, source.FullPath, cancellationToken) ?? []);
        var temp = cache.NewTempPath(key);
        FfmpegRunResult result;
        try
        {
            result = await runner.RunAsync(
                source.FfmpegBinDirectory,
                ConversionRules.BuildArguments(source.FullPath, temp, source.VideoCodec, audioOrdinal),
                source.DurationSeconds,
                ConversionRules.MaxRunTime,
                percent => _states[fileId] = new ConversionState(ConversionStatus.Converting, percent),
                cancellationToken);
        }
        catch
        {
            cache.DiscardTemp(temp);
            throw;
        }

        if (!result.Succeeded)
        {
            cache.DiscardTemp(temp);
            Fail(fileId, FailedMessage);
            return;
        }

        cache.Commit(temp, key);

        // A changed file leaves its older copies behind; they can never be used again.
        var idPart = ConversionRules.FileIdPart(key);
        foreach (var entry in cache.List().Where(e => e.Key != key && ConversionRules.FileIdPart(e.Key) == idPart))
        {
            cache.Delete(entry.Key);
        }

        _states[fileId] = ConversionState.Ready;
    }

    private void Fail(Guid fileId, string message) =>
        _states[fileId] = new ConversionState(ConversionStatus.Failed, 0, message);

    private static string KeyFor(ConversionSource source) =>
        ConversionRules.KeyFor(source.FileId, source.SizeBytes, source.LastWriteUtc);
}
