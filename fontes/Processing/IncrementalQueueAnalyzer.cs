/// <summary>Incremental, index-backed queue analysis. Reuses technical entries only
/// when the normalized path, size, last-write UTC ticks and all associated files
/// still match; analyzes new/modified items one at a time; reports removed paths.
/// The caller commits the outcome only after a completed, non-stale scan.</summary>
sealed class QueueAnalysisLogEvent
{
    public string Kind = ""; // plan, file-start, file-done
    public bool StartupRestore;
    public string Path = "";
    public bool Modified;
    public QueueItem Item;
    public int Total;
    public int Reused;
    public int NewCount;
    public int ModifiedCount;
    public int RemovedCount;
    public List<string> NewPaths = new();
    public List<string> ModifiedPaths = new();
    public List<string> RemovedPaths = new();
}

sealed class QueueAnalysisOutcome
{
    public List<QueueItem> Items = new();
    public List<string> Canonical = new();
    public List<AnalysisIndexEntry> CompletedEntries = new();
    public List<string> RemovedPaths = new();
    public int Total;
    public int Reused;
    public int NewCount;
    public int ModifiedCount;
    public int RemovedCount;
    public List<string> NewPaths = new();
    public List<string> ModifiedPaths = new();
    public bool IndexChanged => CompletedEntries.Count > 0 || RemovedPaths.Count > 0;
}

static class IncrementalQueueAnalyzer
{
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    sealed class Planned
    {
        public string Path = "";
        public string Root = "";
        public bool IsCue;
        public bool IsArchive;
        public string TrackGroup;
        public string CueText;
        public bool Reused;
        public bool New;
        public bool Modified;
        public QueueItem ReusedItem;
    }

    public static QueueAnalysisOutcome AnalyzeFolder(string root, string output, string tempFolder,
        AnalysisIndex index, string priorityPath, bool startupRestore,
        Action<QueueAnalysisLogEvent> log, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var outcome = new QueueAnalysisOutcome();
        var preInvalid = new List<QueueItem>();
        var candidates = new List<string>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return outcome;
        string fullRoot = Path.GetFullPath(root);
        try
        {
            FileSystemPaths.EnsureNoLinks(fullRoot);
            QueueAnalyzer.CollectFiles(fullRoot, output, tempFolder, candidates, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            preInvalid.Add(Invalid(fullRoot, "", "Queue", 0, "Folder analysis: " + ex.Message));
            outcome.Items.AddRange(preInvalid);
            return outcome;
        }
        return AnalyzeCore(candidates, preInvalid, output, tempFolder, fullRoot, true, index,
            priorityPath, startupRestore, log, outcome, token);
    }

    public static QueueAnalysisOutcome AnalyzeFiles(IEnumerable<string> files, string output, string tempFolder,
        AnalysisIndex index, string priorityPath, bool startupRestore,
        Action<QueueAnalysisLogEvent> log, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var outcome = new QueueAnalysisOutcome();
        var preInvalid = new List<QueueItem>();
        var validFiles = new List<string>();
        var seenFiles = new HashSet<string>(Paths);
        foreach (string value in files)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(value)) continue;
            string file;
            try { file = Path.GetFullPath(value); }
            catch (Exception) { continue; }
            if (!File.Exists(file))
            {
                preInvalid.Add(Invalid(file, Path.GetFileName(file), "Disc", 0, "File not found."));
                continue;
            }
            try { FileSystemPaths.EnsureNoLinks(file); }
            catch (Exception ex)
            {
                preInvalid.Add(Invalid(file, Path.GetFileName(file), "Disc", 0, ex.Message));
                continue;
            }
            if (!MediaFiles.IsArchive(file) && !MediaFiles.IsDiscImage(file))
            {
                preInvalid.Add(Invalid(file, Path.GetFileName(file), "Unsupported",
                    SafeLength(file), "Unsupported file type."));
                continue;
            }
            if (seenFiles.Add(file)) validFiles.Add(file);
        }
        return AnalyzeCore(validFiles, preInvalid, output, tempFolder, "", false, index,
            priorityPath, startupRestore, log, outcome, token);
    }

    static QueueAnalysisOutcome AnalyzeCore(List<string> candidates, List<QueueItem> preInvalid,
        string output, string temp, string folderRoot, bool folderMode, AnalysisIndex index,
        string priorityPath, bool startupRestore, Action<QueueAnalysisLogEvent> log,
        QueueAnalysisOutcome outcome, CancellationToken token)
    {
        string priority = AnalysisIndex.NormalizePath(priorityPath ?? "");
        var planned = new List<Planned>();
        var referenced = new HashSet<string>(Paths);
        var trackGroups = new HashSet<string>(Paths);
        var cueFiles = candidates.Where(p => MediaFiles.Extension(p) == ".cue")
            .OrderBy(MediaFiles.NaturalSortKey, Paths).ToList();
        // CUE descriptors first so their BIN/IMG tracks are excluded from top-level entries.
        foreach (string cue in cueFiles)
        {
            token.ThrowIfCancellationRequested();
            var plan = PlanPath(cue, folderMode ? folderRoot : Path.GetDirectoryName(cue) ?? "",
                ".cue", index, token);
            if (plan.Reused)
            {
                var dependencyPaths = index.Peek(cue)?.Dependencies.Select(d => d.Path).ToList()
                    ?? new List<string>();
                foreach (string track in dependencyPaths) referenced.Add(track);
                outcome.Reused++;
                AnalysisDiagnostics.Reused();
                AnalysisDiagnostics.SkippedContentRead();
            }
            else
            {
                string text = null;
                try
                {
                    text = AnalysisIoGate.Run(() => File.ReadAllText(cue), token);
                    string root = Path.GetDirectoryName(cue) ?? "";
                    foreach (string track in MediaFiles.ReadCueReferences(text, cue, root))
                        referenced.Add(track);
                    plan.CueText = text;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { plan.CueText = null; }
            }
            planned.Add(plan);
        }
        var ordered = candidates.Where(p => MediaFiles.Extension(p) != ".cue")
            .OrderBy(MediaFiles.NaturalSortKey, Paths).ToList();
        foreach (string file in ordered)
        {
            token.ThrowIfCancellationRequested();
            if (referenced.Contains(file)) continue;
            string ext = MediaFiles.Extension(file);
            Planned plan;
            if (MediaFiles.IsDiscImage(file))
            {
                string group = MediaFiles.TrackGroup(file);
                if (group != null)
                {
                    if (!trackGroups.Add(group)) continue;
                    plan = PlanPath(file, Path.GetDirectoryName(file) ?? "", group, index, token);
                }
                else
                {
                    plan = PlanPath(file, Path.GetDirectoryName(file) ?? "", "", index, token);
                }
            }
            else if (MediaFiles.IsArchive(file))
            {
                plan = PlanPath(file, Path.GetDirectoryName(file) ?? "", null, index, token);
            }
            else continue;
            if (plan.Reused)
            {
                outcome.Reused++;
                AnalysisDiagnostics.Reused();
                AnalysisDiagnostics.SkippedContentRead();
            }
            planned.Add(plan);
        }

        var plannedPaths = new HashSet<string>(planned.Select(p => p.Path), Paths);
        if (index != null)
        {
            // Scope missing-entry cleanup to the restored folder or explicit pre-invalid
            // paths; never stat or clone the entire cross-folder index on every scan.
            if (folderMode)
            {
                foreach (string removed in index.PathsUnderNotIn(folderRoot, plannedPaths))
                    if (!outcome.RemovedPaths.Contains(removed, Paths)) outcome.RemovedPaths.Add(removed);
            }
            else
            {
                foreach (var invalid in preInvalid)
                {
                    token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(invalid.Path)) continue;
                    string normalized = AnalysisIndex.NormalizePath(invalid.Path);
                    if (index.Contains(normalized) && !outcome.RemovedPaths.Contains(normalized, Paths))
                        outcome.RemovedPaths.Add(normalized);
                }
            }
        }
        outcome.RemovedPaths.Sort(StringComparer.OrdinalIgnoreCase);
        outcome.RemovedCount = outcome.RemovedPaths.Count;
        outcome.NewPaths = planned.Where(p => p.New).Select(p => p.Path)
            .OrderBy(MediaFiles.NaturalSortKey, Paths).ToList();
        outcome.ModifiedPaths = planned.Where(p => p.Modified).Select(p => p.Path)
            .OrderBy(MediaFiles.NaturalSortKey, Paths).ToList();
        outcome.NewCount = outcome.NewPaths.Count;
        outcome.ModifiedCount = outcome.ModifiedPaths.Count;
        outcome.Total = planned.Count + preInvalid.Count;

        log?.Invoke(new QueueAnalysisLogEvent
        {
            Kind = "plan",
            StartupRestore = startupRestore,
            Total = outcome.Total,
            Reused = outcome.Reused,
            NewCount = outcome.NewCount,
            ModifiedCount = outcome.ModifiedCount,
            RemovedCount = outcome.RemovedCount,
            NewPaths = new List<string>(outcome.NewPaths),
            ModifiedPaths = new List<string>(outcome.ModifiedPaths),
            RemovedPaths = new List<string>(outcome.RemovedPaths)
        });

        var pending = planned.Where(p => !p.Reused).ToList();
        var priorityItem = pending.FirstOrDefault(p =>
            Paths.Equals(p.Path, priority));
        if (priorityItem != null)
        {
            pending.Remove(priorityItem);
            pending.Insert(0, priorityItem);
        }
        foreach (var plan in planned.Where(p => p.Reused))
        {
            var item = plan.ReusedItem;
            item.Root = plan.Root;
            outcome.Items.Add(item);
        }
        foreach (var plan in pending)
        {
            token.ThrowIfCancellationRequested();
            log?.Invoke(new QueueAnalysisLogEvent
            {
                Kind = "file-start", Path = plan.Path, Modified = plan.Modified
            });
            QueueItem item;
            try
            {
                item = AnalyzePlanned(plan, token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                // One unreadable/locked item must not discard the rest of the queue.
                item = new QueueItem
                {
                    Path = plan.Path, Root = plan.Root, Name = Path.GetFileName(plan.Path),
                    Kind = plan.IsArchive ? "Archive" : "Disc",
                    Format = MediaFiles.Extension(plan.Path).TrimStart('.').ToUpperInvariant(),
                    Size = SafeLength(plan.Path), Valid = false, DetailKey = ex.Message
                };
            }
            token.ThrowIfCancellationRequested();
            if (index != null)
            {
                var dependencies = AssociatedFiles(plan, item, token);
                bool probed = item.Kind != "Archive" || item.Probed;
                outcome.CompletedEntries.Add(AnalysisIndex.EntryFrom(item, dependencies, probed));
            }
            AnalysisDiagnostics.Analyzed();
            outcome.Items.Add(item);
            log?.Invoke(new QueueAnalysisLogEvent { Kind = "file-done", Path = plan.Path, Item = item });
        }
        outcome.Items.AddRange(preInvalid);
        outcome.Items = outcome.Items.OrderBy(i => MediaFiles.NaturalSortKey(i.Path), Paths).ToList();
        outcome.Canonical = planned.Select(p => p.Path)
            .OrderBy(MediaFiles.NaturalSortKey, Paths).ToList();
        return outcome;
    }

    static Planned PlanPath(string path, string root, string detail, AnalysisIndex index,
        CancellationToken token)
    {
        string full = AnalysisIndex.NormalizePath(path);
        var plan = new Planned
        {
            Path = full, Root = root,
            IsCue = MediaFiles.Extension(full) == ".cue",
            IsArchive = MediaFiles.IsArchive(full),
            TrackGroup = detail != null && detail.Length > 0 && detail != ".cue"
                && MediaFiles.TrackGroup(full) != null ? detail : null
        };
        if (index != null && index.TryReuse(full, out var cached))
        {
            plan.Reused = true;
            plan.ReusedItem = cached.ToQueueItem();
            return plan;
        }
        bool known = index != null && index.Contains(full);
        plan.New = !known;
        plan.Modified = known;
        return plan;
    }

    static QueueItem AnalyzePlanned(Planned plan, CancellationToken token)
    {
        if (plan.IsCue)
            return QueueAnalyzer.AnalyzeDiscWithText(plan.Path, plan.Root, plan.CueText, token);
        if (plan.IsArchive)
            return QueueAnalyzer.AnalyzeArchive(plan.Path, token);
        if (plan.TrackGroup != null)
            return QueueAnalyzer.AnalyzeTrackGroup(plan.Path, plan.Root, token);
        return QueueAnalyzer.AnalyzeDisc(plan.Path, plan.Root, token);
    }

    static List<string> AssociatedFiles(Planned plan, QueueItem item, CancellationToken token)
    {
        var paths = new List<string>();
        try
        {
            if (plan.IsCue)
            {
                string text = plan.CueText;
                if (text == null) text = AnalysisIoGate.Run(() => File.ReadAllText(plan.Path), token);
                paths.AddRange(MediaFiles.ReadCueReferences(text, plan.Path, plan.Root));
            }
            else if (plan.IsArchive)
            {
                paths.AddRange(ArchiveReader.GetVolumes(plan.Path));
                string nextVolume = ArchiveVolumes.MissingNextVolume(plan.Path);
                if (nextVolume.Length > 0) paths.Add(nextVolume);
            }
            else if (plan.TrackGroup != null)
            {
                string baseName = Path.GetFileName(plan.TrackGroup);
                string directory = Path.GetDirectoryName(plan.Path) ?? "";
                if (Directory.Exists(directory))
                {
                    var tracks = Directory.GetFiles(directory).Where(p =>
                        Regex.IsMatch(Path.GetFileName(p), "^" + Regex.Escape(baseName)
                            + @"\s*\(Track\s+\d+\)\.bin$", RegexOptions.IgnoreCase)).ToList();
                    paths.AddRange(tracks);
                    string nextTrack = MediaFiles.MissingNextTrack(tracks);
                    if (nextTrack.Length > 0) paths.Add(nextTrack);
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { }
        return paths;
    }

    static QueueItem Invalid(string path, string name, string kind, long size, string detail) => new()
    {
        Path = path, Name = string.IsNullOrEmpty(name) ? Path.GetFileName(path) : name,
        Kind = kind, Format = MediaFiles.Extension(path).TrimStart('.').ToUpperInvariant(),
        Size = size, Valid = false, DetailKey = detail
    };

    static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; } catch (Exception) { return 0; }
    }
}
