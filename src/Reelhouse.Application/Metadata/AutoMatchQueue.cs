using System.Threading.Channels;

namespace Reelhouse.Application.Metadata;

/// <summary>What the admin pages show about automatic matching for one library.</summary>
public sealed record AutoMatchStatus(bool Running, bool Queued, AutoMatchResult? Last, DateTime? FinishedUtc);

/// <summary>
/// Libraries waiting for an automatic matching run, one at a time. A library already queued or running is
/// not queued again. The last result is kept in memory for the admin pages.
/// </summary>
public sealed class AutoMatchQueue(TimeProvider time)
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Lock _gate = new();
    private readonly HashSet<Guid> _queued = [];
    private readonly HashSet<Guid> _running = [];
    private readonly Dictionary<Guid, (AutoMatchResult Result, DateTime FinishedUtc)> _last = [];

    public ChannelReader<Guid> Reader => _channel.Reader;

    /// <returns>False when this library is already waiting or running.</returns>
    public bool Enqueue(Guid libraryId)
    {
        lock (_gate)
        {
            if (_queued.Contains(libraryId) || _running.Contains(libraryId))
            {
                return false;
            }

            _queued.Add(libraryId);
        }

        _channel.Writer.TryWrite(libraryId);
        return true;
    }

    public void Begin(Guid libraryId)
    {
        lock (_gate)
        {
            _queued.Remove(libraryId);
            _running.Add(libraryId);
        }
    }

    public void End(Guid libraryId, AutoMatchResult result)
    {
        lock (_gate)
        {
            _running.Remove(libraryId);
            _last[libraryId] = (result, time.GetUtcNow().UtcDateTime);
        }
    }

    public AutoMatchStatus StatusOf(Guid libraryId)
    {
        lock (_gate)
        {
            _last.TryGetValue(libraryId, out var last);
            return new AutoMatchStatus(
                _running.Contains(libraryId),
                _queued.Contains(libraryId),
                last.Result,
                _last.ContainsKey(libraryId) ? last.FinishedUtc : null);
        }
    }
}
