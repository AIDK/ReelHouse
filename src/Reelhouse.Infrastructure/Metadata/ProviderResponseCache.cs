namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// In-memory cache of provider answers with an expiry. Shared by every scope, so repeat lookups do not
/// call the provider again. Holds public title data only, never the user's key. Lost on restart.
/// </summary>
public sealed class ProviderResponseCache(TimeProvider time)
{
    public const int MaxEntries = 500;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, (DateTime ExpiresUtc, object Value)> _entries = new(StringComparer.Ordinal);

    public bool TryGet<T>(string key, out T? value) where T : class
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry) && entry.ExpiresUtc > time.GetUtcNow().UtcDateTime && entry.Value is T typed)
            {
                value = typed;
                return true;
            }

            value = null;
            return false;
        }
    }

    public void Set<T>(string key, T value, TimeSpan lifetime) where T : class
    {
        lock (_gate)
        {
            var now = time.GetUtcNow().UtcDateTime;
            if (!_entries.ContainsKey(key) && _entries.Count >= MaxEntries)
            {
                foreach (var expired in _entries.Where(e => e.Value.ExpiresUtc <= now).Select(e => e.Key).ToList())
                {
                    _entries.Remove(expired);
                }

                if (_entries.Count >= MaxEntries)
                {
                    _entries.Remove(_entries.Keys.First());
                }
            }

            _entries[key] = (now + lifetime, value);
        }
    }
}
