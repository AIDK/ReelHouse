using System.Collections.Concurrent;
using System.Threading.Channels;
using Reelhouse.Application.Scanning;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>In-process queue for scan jobs. One background worker reads it; running jobs can be signalled to stop.</summary>
public sealed class ScanQueue : IScanQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(16)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
    });

    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    public ValueTask EnqueueAsync(Guid jobId, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(jobId, cancellationToken);

    public bool RequestCancel(Guid jobId)
    {
        if (!_running.TryGetValue(jobId, out var source))
        {
            return false;
        }

        try
        {
            source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    internal ChannelReader<Guid> Reader => _channel.Reader;

    internal CancellationTokenSource Begin(Guid jobId)
    {
        var source = new CancellationTokenSource();
        _running[jobId] = source;
        return source;
    }

    internal void End(Guid jobId) => _running.TryRemove(jobId, out _);
}
