using System.Text.Json.Serialization;

/// <summary>One associated file (CUE track, BIN track group member or archive volume)
/// whose attributes invalidate a cached technical analysis when changed.</summary>
sealed class AnalysisDependency
{
    [JsonPropertyName("p")] public string Path { get; set; } = "";
    [JsonPropertyName("s")] public long Size { get; set; }
    [JsonPropertyName("m")] public long LastWriteUtcTicks { get; set; }

    public AnalysisDependency Copy() => new()
    {
        Path = Path, Size = Size, LastWriteUtcTicks = LastWriteUtcTicks
    };
}

/// <summary>Technical-only analysis record. It never stores online metadata or covers.</summary>
sealed class AnalysisIndexEntry
{
    [JsonPropertyName("p")] public string Path { get; set; } = "";
    [JsonPropertyName("s")] public long Size { get; set; }
    [JsonPropertyName("m")] public long LastWriteUtcTicks { get; set; }
    [JsonPropertyName("k")] public string Kind { get; set; } = "Disc";
    [JsonPropertyName("f")] public string Format { get; set; } = "";
    [JsonPropertyName("sy")] public string System { get; set; } = "";
    [JsonPropertyName("me")] public string Media { get; set; } = "";
    [JsonPropertyName("se")] public string Serial { get; set; } = "";
    [JsonPropertyName("os")] public string OriginalSerial { get; set; } = "";
    [JsonPropertyName("vl")] public string VolumeLabel { get; set; } = "";
    [JsonPropertyName("r")] public string Region { get; set; } = "";
    [JsonPropertyName("th")] public string TitleHint { get; set; } = "";
    [JsonPropertyName("d")] public string Detection { get; set; } = "";
    [JsonPropertyName("dk")] public string DetailKey { get; set; } = "Ready";
    [JsonPropertyName("ok")] public bool Valid { get; set; } = true;
    [JsonPropertyName("ma")] public bool MediaAmbiguous { get; set; }
    [JsonPropertyName("pr")] public bool Probed { get; set; }
    [JsonPropertyName("dep")] public List<AnalysisDependency> Dependencies { get; set; } = new();
    [JsonPropertyName("la")] public long LastAccessUtcTicks { get; set; }

    public AnalysisIndexEntry Copy() => new()
    {
        Path = Path, Size = Size, LastWriteUtcTicks = LastWriteUtcTicks,
        Kind = Kind, Format = Format, System = System, Media = Media,
        Serial = Serial, OriginalSerial = OriginalSerial, VolumeLabel = VolumeLabel,
        Region = Region, TitleHint = TitleHint, Detection = Detection,
        DetailKey = DetailKey, Valid = Valid, MediaAmbiguous = MediaAmbiguous,
        Probed = Probed, LastAccessUtcTicks = LastAccessUtcTicks,
        Dependencies = Dependencies.Select(d => d.Copy()).ToList()
    };

    public QueueItem ToQueueItem()
    {
        string full = Path;
        return new QueueItem
        {
            Path = full, Root = SafeDirectory(full), Name = global::System.IO.Path.GetFileName(full),
            Kind = Kind, Format = Format, Size = Size, System = this.System, Media = Media,
            Serial = Serial, OriginalSerial = OriginalSerial, VolumeLabel = VolumeLabel,
            Region = Region, TitleHint = TitleHint, Detection = Detection,
            DetailKey = DetailKey, Valid = Valid, MediaAmbiguous = MediaAmbiguous,
            Probed = Probed
        };
    }

    static string SafeDirectory(string path)
    {
        try { return global::System.IO.Path.GetDirectoryName(path) ?? ""; } catch (Exception) { return ""; }
    }
}

/// <summary>Versioned, compact, bounded, atomic and recoverable technical analysis index.
/// It only avoids repeated local reads; online metadata/covers stay memory-only.</summary>
sealed class AnalysisIndex
{
    public const int CurrentSchemaVersion = 1;
    public const string CurrentAnalyzerVersion = "p17-1";
    public const int DefaultMaxEntries = 20000;
    public const long DefaultMaxBytes = 8L * 1024 * 1024;

    sealed class Document
    {
        [JsonPropertyName("v")] public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        [JsonPropertyName("a")] public string AnalyzerVersion { get; set; } = CurrentAnalyzerVersion;
        [JsonPropertyName("e")] public List<AnalysisIndexEntry> Entries { get; set; } = new();
    }

    public sealed class AnalysisIndexDiagnostics
    {
        public int Count;
        public long Bytes;
        public long LastAccessUtcTicks;
    }

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    readonly object gate = new();
    readonly int maxEntries;
    readonly long maxBytes;
    readonly Dictionary<string, AnalysisIndexEntry> entries =
        new(StringComparer.OrdinalIgnoreCase);
    bool dirty;
    long lastAccessCounter;

    public string FilePath { get; }
    public bool WasRecovered { get; private set; }
    public bool WasResetForVersion { get; private set; }
    public string LoadError { get; private set; } = "";
    public int Count { get { lock (gate) { return entries.Count; } } }

    AnalysisIndex(string path, int maxEntries, long maxBytes)
    {
        FilePath = System.IO.Path.GetFullPath(path);
        this.maxEntries = Math.Max(1, maxEntries);
        this.maxBytes = Math.Max(4096, maxBytes);
    }

    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try { return System.IO.Path.GetFullPath(path.Trim()); }
        catch (Exception) { return path.Trim(); }
    }

    public static AnalysisIndex Load(string path,
        int maxEntries = DefaultMaxEntries, long maxBytes = DefaultMaxBytes)
    {
        var index = new AnalysisIndex(path, maxEntries, maxBytes);
        if (!File.Exists(index.FilePath)) return index;
        try
        {
            var info = new FileInfo(index.FilePath);
            if (info.Length > index.maxBytes)
            {
                index.WasRecovered = true;
                index.LoadError = "index file exceeds size bound: " + info.Length + " bytes";
                index.dirty = true;
                return index;
            }
            string text = File.ReadAllText(index.FilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) throw new JsonException("empty index");
            var doc = JsonSerializer.Deserialize<Document>(text, JsonOptions);
            if (doc == null) throw new JsonException("null index");
            if (doc.SchemaVersion != CurrentSchemaVersion
                || !string.Equals(doc.AnalyzerVersion, CurrentAnalyzerVersion, StringComparison.Ordinal))
            {
                index.WasResetForVersion = true;
                index.dirty = true;
                return index;
            }
            foreach (var entry in doc.Entries ?? new List<AnalysisIndexEntry>())
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Path)) continue;
                entry.Path = NormalizePath(entry.Path);
                if (entry.Path.Length == 0 || entry.Size < 0) continue;
                entry.Kind = string.IsNullOrWhiteSpace(entry.Kind) ? "Disc" : entry.Kind;
                entry.Format ??= "";
                entry.System ??= "";
                entry.Media ??= "";
                entry.Serial ??= "";
                entry.OriginalSerial ??= "";
                entry.VolumeLabel ??= "";
                entry.Region ??= "";
                entry.TitleHint ??= "";
                entry.Detection ??= "";
                entry.DetailKey = string.IsNullOrWhiteSpace(entry.DetailKey) ? "Ready" : entry.DetailKey;
                entry.Dependencies = (entry.Dependencies ?? new List<AnalysisDependency>())
                    .Where(d => d != null && !string.IsNullOrWhiteSpace(d.Path))
                    .Select(d => new AnalysisDependency
                    {
                        Path = NormalizePath(d.Path), Size = d.Size,
                        LastWriteUtcTicks = d.LastWriteUtcTicks
                    }).ToList();
                index.entries[entry.Path] = entry;
            }
            index.lastAccessCounter = index.entries.Values
                .Select(e => e.LastAccessUtcTicks).DefaultIfEmpty(0).Max();
            int beforeTrim = index.entries.Count;
            index.TrimToBounds(index.entries.Values.OrderBy(e => e.LastAccessUtcTicks).ToList());
            if (index.entries.Count != beforeTrim) index.dirty = true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException)
        {
            index.entries.Clear();
            index.WasRecovered = true;
            index.LoadError = ex.Message;
            index.dirty = true;
        }
        return index;
    }

    public bool Contains(string path)
    {
        string full = NormalizePath(path);
        lock (gate) return entries.ContainsKey(full);
    }

    public List<AnalysisIndexEntry> Snapshot()
    {
        lock (gate) return entries.Values.Select(e => e.Copy()).ToList();
    }

    public AnalysisIndexEntry Peek(string path)
    {
        string full = NormalizePath(path);
        lock (gate) return entries.TryGetValue(full, out var entry) ? entry.Copy() : null;
    }

    /// <summary>Returns a cloned entry when the file and all associated files still
    /// match their recorded size and last-write UTC ticks.</summary>
    public bool TryReuse(string path, out AnalysisIndexEntry entry)
    {
        entry = null;
        string full = NormalizePath(path);
        AnalysisIndexEntry cached;
        lock (gate)
        {
            if (!entries.TryGetValue(full, out cached)) return false;
            cached = cached.Copy();
        }
        FileStamp stamp;
        if (!TryStamp(full, out stamp) || stamp.Size != cached.Size
            || stamp.Ticks != cached.LastWriteUtcTicks) return false;
        foreach (var dependency in cached.Dependencies)
            if (!DependencyMatches(dependency)) return false;
        lock (gate)
        {
            if (!entries.TryGetValue(full, out var current)) return false;
            // A concurrent probe/update may have replaced the entry while the IO
            // checks ran; never return the stale snapshot in that case.
            if (current.Size != cached.Size || current.LastWriteUtcTicks != cached.LastWriteUtcTicks
                || !SameContent(current, cached)) return false;
            current.LastAccessUtcTicks = NextAccess();
            entry = current.Copy();
        }
        return true;
    }

    public static bool TryStamp(string path, out FileStamp stamp)
    {
        stamp = default;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return false;
            stamp = new FileStamp(info.Length, info.LastWriteTimeUtc.Ticks);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static AnalysisDependency DependencyFor(string path)
    {
        string full = NormalizePath(path);
        if (TryStamp(full, out var stamp))
            return new AnalysisDependency { Path = full, Size = stamp.Size, LastWriteUtcTicks = stamp.Ticks };
        // Negative size records a missing associated file: if it later appears the
        // signature changes and the cached analysis is invalidated.
        return new AnalysisDependency { Path = full, Size = -1, LastWriteUtcTicks = 0 };
    }

    static bool DependencyMatches(AnalysisDependency dependency)
    {
        if (dependency == null) return true;
        string full = NormalizePath(dependency.Path);
        if (dependency.Size < 0) return !File.Exists(full);
        if (!TryStamp(full, out var stamp)) return false;
        return stamp.Size == dependency.Size && stamp.Ticks == dependency.LastWriteUtcTicks;
    }

    long NextAccess()
    {
        long now = DateTime.UtcNow.Ticks;
        if (now <= lastAccessCounter) now = lastAccessCounter + 1;
        lastAccessCounter = now;
        return now;
    }

    public static AnalysisIndexEntry EntryFrom(QueueItem item, IEnumerable<string> dependencies,
        bool probed, long accessTicks = 0)
    {
        string full = NormalizePath(item.Path);
        TryStamp(full, out var stamp);
        return new AnalysisIndexEntry
        {
            Path = full, Size = stamp.Size, LastWriteUtcTicks = stamp.Ticks,
            Kind = item.Kind, Format = item.Format, System = item.System, Media = item.Media,
            Serial = item.Serial, OriginalSerial = item.OriginalSerial,
            VolumeLabel = item.VolumeLabel, Region = item.Region, TitleHint = item.TitleHint,
            Detection = item.Detection, DetailKey = item.DetailKey, Valid = item.Valid,
            MediaAmbiguous = item.MediaAmbiguous, Probed = probed,
            LastAccessUtcTicks = accessTicks > 0 ? accessTicks : DateTime.UtcNow.Ticks,
            Dependencies = (dependencies ?? Array.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(DependencyFor)
                .GroupBy(d => d.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First()).ToList()
        };
    }

    /// <summary>Commits a fully completed analysis batch, prunes to bounds and saves
    /// atomically. Reused-only scans call this with no upserts/removals and do not write.</summary>
    public bool Commit(IEnumerable<AnalysisIndexEntry> upserts, IEnumerable<string> removedPaths)
    {
        bool changed = false;
        lock (gate)
        {
            foreach (string removed in removedPaths ?? Array.Empty<string>())
            {
                string full = NormalizePath(removed);
                if (entries.Remove(full)) changed = true;
            }
            foreach (var entry in upserts ?? Array.Empty<AnalysisIndexEntry>())
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Path)) continue;
                string full = NormalizePath(entry.Path);
                entry.Path = full;
                long access = entry.LastAccessUtcTicks;
                if (access <= 0 || access <= lastAccessCounter)
                    access = NextAccess();
                else
                    lastAccessCounter = Math.Max(lastAccessCounter, access);
                entry.LastAccessUtcTicks = access;
                if (!entries.TryGetValue(full, out var existing)
                    || !SameSignature(existing, entry) || !SameContent(existing, entry))
                {
                    entries[full] = entry.Copy();
                    changed = true;
                }
                else if (existing.LastAccessUtcTicks < access)
                {
                    existing.LastAccessUtcTicks = access;
                }
            }
            if (changed)
            {
                TrimToBounds(entries.Values.OrderBy(e => e.LastAccessUtcTicks).ToList());
                dirty = true;
            }
        }
        if (!changed && !dirty) return false;
        return Save();
    }

    public bool UpdateFromProbe(QueueItem item)
    {
        string full = NormalizePath(item?.Path ?? "");
        if (full.Length == 0) return false;
        AnalysisIndexEntry existing;
        lock (gate)
        {
            // Never insert a probe-only entry without the recorded associated-file
            // dependencies; the completed analysis commit owns creation.
            if (!entries.TryGetValue(full, out existing)) return false;
        }
        var dependencies = existing.Dependencies.Select(d => d.Path).ToList();
        var entry = EntryFrom(item, dependencies, item.Probed);
        bool changed;
        lock (gate)
        {
            if (!entries.TryGetValue(full, out var old)) return false;
            changed = !SameSignature(old, entry) || !SameContent(old, entry);
            if (changed)
            {
                entry.LastAccessUtcTicks = NextAccess();
                entries[full] = entry;
                TrimToBounds(entries.Values.OrderBy(e => e.LastAccessUtcTicks).ToList());
                dirty = true;
            }
        }
        return changed && Save();
    }

    static bool SameSignature(AnalysisIndexEntry a, AnalysisIndexEntry b) =>
        a.Size == b.Size && a.LastWriteUtcTicks == b.LastWriteUtcTicks;

    static bool SameContent(AnalysisIndexEntry a, AnalysisIndexEntry b) =>
        a.Kind == b.Kind && a.Format == b.Format && a.System == b.System
        && a.Media == b.Media && a.Serial == b.Serial
        && a.OriginalSerial == b.OriginalSerial && a.VolumeLabel == b.VolumeLabel
        && a.Region == b.Region && a.TitleHint == b.TitleHint
        && a.Detection == b.Detection && a.DetailKey == b.DetailKey
        && a.Valid == b.Valid && a.MediaAmbiguous == b.MediaAmbiguous
        && a.Probed == b.Probed
        && a.Dependencies.Count == b.Dependencies.Count
        && SameDependencies(a.Dependencies, b.Dependencies);

    static bool SameDependencies(List<AnalysisDependency> left, List<AnalysisDependency> right)
    {
        var orderedLeft = left.OrderBy(d => NormalizePath(d.Path), StringComparer.OrdinalIgnoreCase).ToList();
        var orderedRight = right.OrderBy(d => NormalizePath(d.Path), StringComparer.OrdinalIgnoreCase).ToList();
        for (int i = 0; i < orderedLeft.Count; i++)
        {
            if (!string.Equals(NormalizePath(orderedLeft[i].Path), NormalizePath(orderedRight[i].Path),
                    StringComparison.OrdinalIgnoreCase)
                || orderedLeft[i].Size != orderedRight[i].Size
                || orderedLeft[i].LastWriteUtcTicks != orderedRight[i].LastWriteUtcTicks)
                return false;
        }
        return true;
    }

    void TrimToBounds(List<AnalysisIndexEntry> orderedByAccess)
    {
        int index = 0;
        while (entries.Count > maxEntries && index < orderedByAccess.Count)
        {
            entries.Remove(orderedByAccess[index].Path);
            index++;
        }
    }

    bool Save()
    {
        lock (gate)
        {
            if (!dirty) return false;
            string json = "";
            long bytes = 0;
            var pruned = new List<AnalysisIndexEntry>();
            try
            {
                while (true)
                {
                    var doc = new Document
                    {
                        SchemaVersion = CurrentSchemaVersion,
                        AnalyzerVersion = CurrentAnalyzerVersion,
                        Entries = entries.Values
                            .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ToList()
                    };
                    json = JsonSerializer.Serialize(doc, JsonOptions);
                    bytes = Encoding.UTF8.GetByteCount(json);
                    if (bytes <= maxBytes || entries.Count <= 1) break;
                    int remove = Math.Max(1, entries.Count / 4);
                    foreach (var old in entries.Values
                        .OrderBy(e => e.LastAccessUtcTicks).Take(remove).ToList())
                    {
                        entries.Remove(old.Path);
                        pruned.Add(old);
                    }
                }
                PreferencesStore.SaveAtomic(FilePath, json);
            }
            catch
            {
                // A failed atomic save must not permanently discard in-memory entries.
                foreach (var entry in pruned)
                    entries[entry.Path] = entry;
                throw;
            }
            dirty = false;
            return true;
        }
    }

    /// <summary>Lists normalized entry paths inside the folder that were not part of
    /// the completed scan, without cloning entries or stats for unrelated folders.</summary>
    public List<string> PathsUnderNotIn(string folderRoot, ISet<string> plannedPaths)
    {
        string root = NormalizePath(folderRoot).TrimEnd('\\', '/');
        string prefix = root + "\\";
        var result = new List<string>();
        lock (gate)
        {
            foreach (string path in entries.Keys)
            {
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (!plannedPaths.Contains(path)) result.Add(path);
            }
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    public AnalysisIndexDiagnostics Diagnostics()
    {
        lock (gate)
        {
            return new AnalysisIndexDiagnostics
            {
                Count = entries.Count,
                Bytes = File.Exists(FilePath) ? new FileInfo(FilePath).Length : 0,
                LastAccessUtcTicks = lastAccessCounter
            };
        }
    }
}

readonly record struct FileStamp(long Size, long Ticks);
