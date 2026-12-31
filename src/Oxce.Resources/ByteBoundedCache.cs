namespace Oxce.Resources;

/// <summary>Decoded values up to a number of bytes, of which the least recently used ones go first. Its owner holds the lock.</summary>
internal sealed class ByteBoundedCache<TKey>(long maximumBytes)
    where TKey : notnull
{
    private readonly Dictionary<TKey, Entry> _entries = [];
    private readonly LinkedList<TKey> _leastRecentlyUsed = [];

    public int Count => _entries.Count;

    public long CurrentBytes { get; private set; }

    public long Evictions { get; private set; }

    /// <summary>The value, which is then the most recently used one.</summary>
    public bool TryGet(TKey key, out object? value)
    {
        value = null;
        if (!_entries.TryGetValue(key, out var entry)) return false;
        _leastRecentlyUsed.Remove(entry.Node);
        _leastRecentlyUsed.AddLast(entry.Node);
        value = entry.Value;
        return true;
    }

    /// <summary>Adds a value that is not there yet, unless it is larger than the whole cache or the cache keeps nothing.</summary>
    public void Add(TKey key, object value, long sizeBytes)
    {
        if (maximumBytes == 0 || sizeBytes > maximumBytes) return;
        while (CurrentBytes > maximumBytes - sizeBytes)
        {
            var oldest = _leastRecentlyUsed.First ?? throw new InvalidOperationException("Cache accounting is inconsistent.");
            _entries.Remove(oldest.Value, out var entry);
            _leastRecentlyUsed.RemoveFirst();
            CurrentBytes -= entry!.SizeBytes;
            Evictions++;
        }
        _entries.Add(key, new Entry(value, sizeBytes, _leastRecentlyUsed.AddLast(key)));
        CurrentBytes += sizeBytes;
    }

    public void Clear()
    {
        _entries.Clear();
        _leastRecentlyUsed.Clear();
        CurrentBytes = 0;
    }

    private sealed record Entry(object Value, long SizeBytes, LinkedListNode<TKey> Node);
}
