/// <summary>Memory-only, bounded store of covers already obtained during
/// identification. The conversion engine reads from it when the owner enabled
/// sidecar saving; it never performs network requests or persists a cover
/// catalog/cache across sessions.</summary>
sealed class LoadedCover
{
    public byte[] Bytes = Array.Empty<byte>();
    public string Format = "";
    public string Provider = "";
    public string Url = "";
    public int Width;
    public int Height;
}

sealed class SessionCoverStore
{
    const int MaxEntries = 32;
    const long MaxBytes = 16 * 1024 * 1024;

    readonly object gate = new();
    readonly Dictionary<string, LoadedCover> entries = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> order = new();
    long totalBytes;

    public static string Key(string serial, string platform)
    {
        string canonical = SerialNormalizer.Normalize(serial ?? "");
        string normalizedPlatform = platform is "PS1" or "PS2" ? platform : "";
        return normalizedPlatform.Length == 0 || canonical.Length == 0
            ? "" : normalizedPlatform + "|" + canonical;
    }

    public void Store(string serial, string platform, CoverResult result)
    {
        if (result == null || result.Status != CoverStatus.Loaded
            || result.Bytes == null || result.Bytes.Length == 0
            || result.Bytes.Length > CoverImageValidator.MaxBytes)
            return;
        string key = Key(serial, platform);
        if (key.Length == 0) return;
        if (!CoverImageValidator.TryInspect(result.Bytes, out int width, out int height, out _))
            return;
        string format = CoverImageValidator.DetectFormat(result.Bytes);
        if (format.Length == 0) return;
        var cover = new LoadedCover
        {
            Bytes = result.Bytes.ToArray(), Format = format, Provider = result.Provider ?? "",
            Url = result.Url ?? "", Width = width, Height = height
        };
        lock (gate)
        {
            if (entries.TryGetValue(key, out var old))
                totalBytes -= old.Bytes.Length;
            entries[key] = cover;
            order.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
            order.Add(key);
            totalBytes += cover.Bytes.Length;
            while (entries.Count > MaxEntries || totalBytes > MaxBytes)
            {
                string oldest = order[0];
                order.RemoveAt(0);
                if (!entries.Remove(oldest, out var victim)) continue;
                totalBytes -= victim.Bytes.Length;
            }
        }
    }

    public LoadedCover Find(string serial, string platform)
    {
        string key = Key(serial, platform);
        if (key.Length == 0) return null;
        lock (gate)
        {
            return entries.TryGetValue(key, out var cover) ? cover : null;
        }
    }

    public int Count
    {
        get { lock (gate) return entries.Count; }
    }

    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            order.Clear();
            totalBytes = 0;
        }
    }
}
