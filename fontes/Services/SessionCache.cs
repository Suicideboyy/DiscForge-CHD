/// <summary>Bounded in-memory LRU cache for the process session only. It never writes
/// to disk and evicts expired or least-recently-used entries when limits are met.</summary>
sealed class SessionLruCache<TKey, TValue>
{
    sealed class Entry
    {
        public TKey Key;
        public TValue Value;
        public long Size;
        public DateTimeOffset ExpiresAt;
    }

    readonly object gate = new();
    readonly Dictionary<TKey, LinkedListNode<Entry>> map;
    readonly LinkedList<Entry> order = new();
    readonly int maxEntries;
    readonly long maxBytes;
    readonly TimeSpan ttl;
    readonly Func<TValue, long> sizeOf;
    readonly TimeProvider time;
    long totalBytes;

    public SessionLruCache(int maxEntries, long maxBytes, TimeSpan ttl,
        Func<TValue, long> sizeOf = null, TimeProvider time = null, IEqualityComparer<TKey> comparer = null)
    {
        this.maxEntries = Math.Max(1, maxEntries);
        this.maxBytes = Math.Max(1, maxBytes);
        this.ttl = ttl > TimeSpan.Zero ? ttl : TimeSpan.FromMinutes(1);
        this.sizeOf = sizeOf ?? (_ => 1);
        this.time = time ?? TimeProvider.System;
        map = new Dictionary<TKey, LinkedListNode<Entry>>(comparer ?? EqualityComparer<TKey>.Default);
    }

    public int Count { get { lock (gate) { SweepExpired(); return map.Count; } } }
    public long TotalBytes { get { lock (gate) { SweepExpired(); return totalBytes; } } }

    void SweepExpired()
    {
        DateTimeOffset now = time.GetUtcNow();
        var node = order.First;
        while (node != null)
        {
            var next = node.Next;
            if (node.Value.ExpiresAt <= now) Remove(node);
            node = next;
        }
    }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (gate)
        {
            if (!map.TryGetValue(key, out var node))
            {
                value = default;
                return false;
            }
            if (node.Value.ExpiresAt <= time.GetUtcNow())
            {
                Remove(node);
                value = default;
                return false;
            }
            order.Remove(node);
            order.AddFirst(node);
            value = node.Value.Value;
            return true;
        }
    }

    public void Set(TKey key, TValue value)
    {
        long size = Math.Max(0, sizeOf(value));
        if (size > maxBytes) return;
        lock (gate)
        {
            SweepExpired();
            if (map.TryGetValue(key, out var existing)) Remove(existing);
            var node = new LinkedListNode<Entry>(new Entry
            {
                Key = key, Value = value, Size = size, ExpiresAt = time.GetUtcNow() + ttl
            });
            order.AddFirst(node);
            map[key] = node;
            totalBytes += size;
            while (map.Count > maxEntries || totalBytes > maxBytes)
            {
                var last = order.Last;
                if (last == null) break;
                Remove(last);
            }
        }
    }

    public void Remove(TKey key)
    {
        lock (gate)
        {
            if (map.TryGetValue(key, out var node)) Remove(node);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            map.Clear();
            order.Clear();
            totalBytes = 0;
        }
    }

    void Remove(LinkedListNode<Entry> node)
    {
        order.Remove(node);
        map.Remove(node.Value.Key);
        totalBytes = Math.Max(0, totalBytes - node.Value.Size);
    }
}
