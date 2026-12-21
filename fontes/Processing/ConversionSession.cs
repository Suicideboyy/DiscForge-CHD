

sealed partial class ConversionSession : IDisposable
{
    readonly EncoderSettings _settings;
    readonly Action<string> _report;
    readonly string _temporaryDirectory;

    readonly object _logLock = new object();
    int _successfulEntries;
    int _existingEntries;
    int _failedEntries;
    string _workingDirectory;
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    readonly ToolRunner toolRunner;
    readonly ArchiveReader archiveReader;
    readonly OutputNaming outputNaming;
    readonly object earlyLock = new();
    readonly HashSet<string> earlyPublished = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, GameInfo> prefetchedEarly = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ProbeEntry> probes = new(StringComparer.OrdinalIgnoreCase);
    readonly CancellationTokenSource probeAbort;
    string activeArchiveSource = "";
    long activeArchivePacked;
    int entryGeneration;
    bool earlyPublishing;
    bool probesClosed;
    string lastEntryConfiguration = "";
    StreamWriter sessionLog;

    sealed class ProbeEntry
    {
        public Task Task;
        public CancellationTokenSource Cancel;
    }

    public ConversionSession(EncoderSettings settings, Action<string> report, string temporaryDirectory)
    {
        _settings = settings;
        _report = report;
        _temporaryDirectory = temporaryDirectory;
        probeAbort = CancellationTokenSource.CreateLinkedTokenSource(Engine.Token);
        toolRunner = new ToolRunner(Say, () => _workingDirectory ?? _temporaryDirectory, ReportToolProgress);
        archiveReader = new ArchiveReader(Say, OnPartialArchiveFile,
            fraction => ProgressStage(ProgressTracker.Extracting, fraction, false));
        outputNaming = new OutputNaming(settings.Output);
    }

    void BeginEntryProbe(string source, long packed)
    {
        lock (earlyLock)
        {
            while (earlyPublishing) Monitor.Wait(earlyLock);
            entryGeneration++;
            activeArchiveSource = source ?? "";
            activeArchivePacked = packed;
        }
    }

    void EndEntryProbe()
    {
        lock (earlyLock)
        {
            while (earlyPublishing) Monitor.Wait(earlyLock);
            entryGeneration++;
            activeArchiveSource = "";
            activeArchivePacked = 0;
        }
    }

    void OnPartialArchiveFile(string candidatePath, bool complete)
    {
        string source;
        long packed;
        int generation;
        ProbeEntry entry;
        lock (earlyLock)
        {
            source = activeArchiveSource;
            packed = activeArchivePacked;
            generation = entryGeneration;
            if (probesClosed || source.Length == 0 || earlyPublished.Contains(source)) return;
            if (probes.TryGetValue(source, out var active) && !active.Task.IsCompleted) return;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(probeAbort.Token);
            entry = new ProbeEntry { Cancel = cts };
            entry.Task = Task.Run(() =>
            {
                try { ProbePartialDisc(source, candidatePath, packed, generation, complete, cts.Token); }
                finally
                {
                    lock (earlyLock)
                        if (probes.TryGetValue(source, out var current) && ReferenceEquals(current, entry))
                            probes.Remove(source);
                    try { cts.Dispose(); } catch (Exception) { }
                }
            });
            probes[source] = entry;
        }
    }

    // Runs synchronously on the background prefetch extraction thread; never on
    // the main conversion pipeline and its completion is owned by the prefetch task.
    void OnPrefetchedPartialFile(string source, long packed, string candidatePath, bool complete)
    {
        CancellationToken token;
        lock (earlyLock)
        {
            if (probesClosed || earlyPublished.Contains(source) || prefetchedEarly.ContainsKey(source)) return;
            token = probeAbort.Token;
        }
        try
        {
            if (token.IsCancellationRequested) return;
            var identity = SystemClassifier.DetectIdentity(candidatePath, null,
                Path.GetDirectoryName(candidatePath) ?? "", !complete, token);
            if (identity.System is not ("PS1" or "PS2")
                || !SerialNormalizer.IsCanonical(identity.Serial)) return;
            var early = BuildEarlyGame(source, packed, identity);
            lock (earlyLock)
            {
                if (probesClosed || token.IsCancellationRequested || earlyPublished.Contains(source)) return;
                prefetchedEarly[source] = early;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
    }

    static GameInfo BuildEarlyGame(string source, long packed, DiscIdentity identity) => new()
    {
        Source = source, Image = source, Title = MediaFiles.OutputStem(source),
        SourceFormat = Path.GetExtension(source).TrimStart('.').ToUpperInvariant(),
        SourceSize = packed, CurrentFormat =
            Path.GetExtension(source).TrimStart('.').ToUpperInvariant(),
        CurrentSize = packed, Status = "EXTRACTING", System = identity.System,
        Serial = identity.Serial, OriginalSerial = identity.OriginalSerial,
        VolumeLabel = identity.VolumeLabel,
        Detection = "Early disc header while decompressing"
    };

    void PublishEarly(string source, GameInfo info)
    {
        Say("Early identification: " + info.Serial + " (" + info.System + ")");
        Show(info);
    }

    void PublishStoredEarly(string source)
    {
        GameInfo early;
        lock (earlyLock)
        {
            if (earlyPublished.Contains(source)
                || !prefetchedEarly.Remove(source, out early)) return;
            if (probeAbort.Token.IsCancellationRequested) return;
            earlyPublished.Add(source);
            earlyPublishing = true;
        }
        try
        {
            if (!probeAbort.Token.IsCancellationRequested) PublishEarly(source, early);
        }
        finally
        {
            lock (earlyLock)
            {
                earlyPublishing = false;
                Monitor.PulseAll(earlyLock);
            }
        }
    }

    void ProbePartialDisc(string source, string candidatePath, long packed, int generation,
        bool complete, CancellationToken token)
    {
        try
        {
            if (token.IsCancellationRequested) return;
            var identity = SystemClassifier.DetectIdentity(candidatePath, null,
                Path.GetDirectoryName(candidatePath) ?? "", !complete, token);
            if (identity.System is not ("PS1" or "PS2")
                || !SerialNormalizer.IsCanonical(identity.Serial)) return;
            var early = BuildEarlyGame(source, packed, identity);
            lock (earlyLock)
            {
                if (probesClosed || generation != entryGeneration
                    || !string.Equals(source, activeArchiveSource,
                    StringComparison.OrdinalIgnoreCase) || token.IsCancellationRequested
                    || !earlyPublished.Add(source)) return;
                // Reserve publication under the lock; EndEntryProbe waits for the
                // in-flight callback instead of holding the lock across log I/O.
                earlyPublishing = true;
            }
            try
            {
                if (!token.IsCancellationRequested) PublishEarly(source, early);
            }
            finally
            {
                lock (earlyLock)
                {
                    earlyPublishing = false;
                    Monitor.PulseAll(earlyLock);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }
    }

    async Task CancelAndWaitProbeAsync(string source)
    {
        ProbeEntry entry;
        lock (earlyLock)
        {
            if (!probes.Remove(source, out entry)) return;
        }
        try { entry.Cancel.Cancel(); } catch (Exception) { }
        try { await entry.Task.ConfigureAwait(false); } catch (Exception) { }
    }

    async Task CancelAndWaitAllProbesAsync()
    {
        ProbeEntry[] entries;
        lock (earlyLock)
        {
            probesClosed = true;
            entries = probes.Values.ToArray();
            probes.Clear();
        }
        foreach (var entry in entries)
        {
            try { entry.Cancel.Cancel(); } catch (Exception) { }
        }
        foreach (var entry in entries)
        {
            try { await entry.Task.ConfigureAwait(false); } catch (Exception) { }
        }
    }

    static void CopyCancellable(string source, string destination, CancellationToken token,
        Action<double> progress = null)
    {
        token.ThrowIfCancellationRequested();
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            131072, FileOptions.SequentialScan);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 131072, FileOptions.SequentialScan);
        byte[] buffer = new byte[131072];
        long total = Math.Max(1, input.Length), written = 0;
        progress?.Invoke(0);
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            output.Write(buffer, 0, count);
            written += count;
            progress?.Invoke(Math.Clamp((double)written / total, 0, 1));
        }
        progress?.Invoke(1.0);
    }

    IEnumerable<string> Sources(string root)
    {
        foreach (string f in Directory.GetFiles(root))
        {
            FileSystemPaths.EnsureNoLinks(f);
            yield return f;
        }

        foreach (string d in Directory.GetDirectories(root))
        {
            if (Paths.Equals(d, _settings.Output) || FileSystemPaths.IsInside(d, _settings.Output)
                || Paths.Equals(d, _temporaryDirectory))
            {
                continue;
            }

            FileSystemPaths.EnsureNoLinks(d);
            foreach (string f in Sources(d))
            {
                yield return f;
            }
        }
    }

    public async Task<int> Run()
    {
        Say(AppInfo.DisplayName + " — " + DateTime.Now);
        if (BundledTools.Selection != null)
            Say("CPU: " + BundledTools.Cpu.Describe() + " | " + BundledTools.Selection.LogLine());
        if (_settings.LegacyCompatibility)
            Say(BundledTools.ChdV4CompatibilityLogLine());
        Say("Source: " + _settings.Input + " | Output: " + _settings.Output);
        var sources = new List<string>();
        var entries = new List<(string Path, string Root)>();
        var explicitQueue = _settings.QueueFiles != null && _settings.QueueFiles.Count > 0;
        var discInputs = new List<DiscInput>();
        if (explicitQueue)
        {
            var cueTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var referencedTracks = QueueAnalyzer.CueReferences(_settings.QueueFiles, cueTexts);
            var seenGroups = new HashSet<string>(Paths);
            foreach (string queued in _settings.QueueFiles)
            {
                FileSystemPaths.EnsureNoLinks(queued);
                if (referencedTracks.Contains(queued)) continue;
                string group = MediaFiles.TrackGroup(queued);
                if (group != null && !seenGroups.Add(group)) continue;
                string entryRoot = Path.GetDirectoryName(queued) ?? _settings.Input;
                entries.Add((queued, entryRoot));
                if (!MediaFiles.IsArchive(queued))
                {
                    discInputs.Add(new DiscInput
                    {
                        Path = queued,
                        CueText = MediaFiles.Extension(queued) == ".cue"
                            ? (cueTexts.TryGetValue(queued, out string text) ? text : File.ReadAllText(queued))
                            : null
                    });
                }
            }
            entries = entries.OrderBy(e => MediaFiles.NaturalSortKey(e.Path), Paths).ToList();
        }
        else
        {
            sources = Sources(_settings.Input).ToList();
            var images = MediaFiles.SelectDiscInputs(sources.Where(MediaFiles.IsDiscImage),
                _settings.Input, null);
            discInputs = images;
            entries = images.Select(m => (Path: m.Path, Root: _settings.Input))
                .Concat(sources.Where(MediaFiles.IsArchive).Select(p => (Path: p, Root: _settings.Input)))
                .OrderBy(e => MediaFiles.NaturalSortKey(e.Path), Paths).ToList();
        }
        Prefetch pending = null;
        try
        {
        for (int i = 0; i < entries.Count; i++)
        {
            if (pending != null && pending.Index != i)
                await CleanupPrefetchAsync(pending).ConfigureAwait(false);
            pending = pending != null && pending.Index == i ? pending : null;
            Engine.ThrowIfCancelled();
            if (Engine.PauseRequested)
            {
                await CleanupPrefetchAsync(pending).ConfigureAwait(false);
                pending = null;
                return 2;
            }

            string source = entries[i].Path;
            string entryRoot = entries[i].Root;
            string entryOutcome = "success";
            Task prefetchedTask = null;
            CancellationTokenSource prefetchedCancel = null;
            List<FileSnapshot> prefetchedSnapshots = null;
            long prefetchedPacked = 0;
            if (pending != null)
            {
                _workingDirectory = pending.WorkingDirectory;
                prefetchedTask = pending.Task;
                prefetchedCancel = pending.Cancel;
                prefetchedSnapshots = pending.Snapshots;
                prefetchedPacked = pending.Packed;
                pending = null;
            }
            else
            {
                _workingDirectory = Path.Combine(_temporaryDirectory, "native-" + Guid.NewGuid().ToString("N"));
            }
            try
            {
                Say("Entrada " + (i + 1) + " / " + entries.Count + ": " + Path.GetFileName(source));
                bool extractionPlanned = MediaFiles.IsArchive(source)
                    || MediaFiles.Extension(source) == ".chd";
                ProgressStartEntry(i, entries.Count, extractionPlanned, Path.GetFileName(source));
                Directory.CreateDirectory(_workingDirectory);
                if (MediaFiles.IsArchive(source))
                {
                    var snapshots = prefetchedSnapshots
                        ?? ArchiveReader.GetVolumes(source).Select(p => new FileSnapshot(p)).ToList();
                    long packed = prefetchedPacked > 0 ? prefetchedPacked : snapshots.Sum(p => p.Size);
                    BeginEntryProbe(source, packed);
                    string unpacked = Path.Combine(_workingDirectory, "unpacked");
                    try
                    {
                        await PreviewArchiveAsync(source, unpacked, packed).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Stop a running prefetch before the entry finally deletes the
                        // workspace, so extraction never writes into a deleted directory.
                        if (prefetchedTask != null)
                        {
                            try { prefetchedCancel?.Cancel(); } catch (Exception) { }
                            try { await prefetchedTask.ConfigureAwait(false); } catch (Exception) { }
                        }
                        throw;
                    }
                    Say("Descompactando: " + Path.GetFileName(source));
                    ProgressStage(ProgressTracker.Extracting, 0, false);
                    if (prefetchedTask != null)
                    {
                        try
                        {
                            using var registration = Engine.Token.Register(() =>
                            {
                                try { prefetchedCancel?.Cancel(); } catch (Exception) { }
                            });
                            if (!prefetchedTask.IsCompleted)
                                ProgressStage(ProgressTracker.Extracting, null, true);
                            await prefetchedTask.ConfigureAwait(false);
                            ProgressStage(ProgressTracker.Extracting, 1.0, false);
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception)
                        {
                            // The prefetch may have failed while the sibling entry still
                            // occupied temporary space; retry once sequentially now that
                            // only this entry's workspace remains. Genuine archive errors
                            // (limits, corruption) simply reproduce with the clear message.
                            try
                            {
                                if (Directory.Exists(unpacked))
                                {
                                    try { Directory.Delete(unpacked, true); }
                                    catch (Exception)
                                    {
                                        foreach (string stale in FileSystemPaths.EnumerateFiles(unpacked))
                                        {
                                            try { File.Delete(stale); } catch (Exception) { }
                                        }
                                        try { Directory.Delete(unpacked, true); } catch (Exception) { }
                                    }
                                }
                            }
                            catch (Exception) { }
                            Directory.CreateDirectory(unpacked);
                            await archiveReader.ExtractAsync(source, unpacked).ConfigureAwait(false);
                            ProgressStage(ProgressTracker.Extracting, 1.0, false);
                        }
                    }
                    else
                    {
                        Directory.CreateDirectory(unpacked);
                        await archiveReader.ExtractAsync(source, unpacked).ConfigureAwait(false);
                        ProgressStage(ProgressTracker.Extracting, 1.0, false);
                    }
                    var files = FileSystemPaths.EnumerateFiles(unpacked).ToList();
                    if (files.Count == 1 && MediaFiles.Extension(files[0]) == ".tar")
                    {
                        string nested = Path.Combine(_workingDirectory, "tar");
                        Directory.CreateDirectory(nested);
                        await archiveReader.ExtractAsync(files[0], nested).ConfigureAwait(false);
                        unpacked = nested;
                        files = FileSystemPaths.EnumerateFiles(unpacked).ToList();
                    }

                    PublishStoredEarly(source);
                    var reconstructed = MediaFiles.ReconstructTrackCues(files, unpacked);
                    if (reconstructed.Count > 0)
                    {
                        Say("Reconstructed CUE: pregaps and additional indices are unknown. "
                            + "The original archive will be preserved.");
                        files.AddRange(reconstructed);
                    }

                    var media = MediaFiles.SelectDiscInputs(files, unpacked, null);
                    if (media.Count == 0)
                    {
                        throw new IOException("No disc image found.");
                    }

                    EndEntryProbe();
                    pending = StartPrefetch(entries, i);
                    bool allNew = true;
                    var saved = new List<FileSnapshot>();
                    var outputs = new HashSet<string>(Paths);
                    for (int d = 0; d < media.Count; d++)
                    {
                        var result = await Convert(source, media[d], unpacked, d, media.Count, packed,
                            outputs).ConfigureAwait(false);
                        if (result == null)
                        {
                            allNew = false;
                        }
                        else
                        {
                            saved.Add(new FileSnapshot(result));
                        }
                    }

                    if (allNew)
                    {
                        _successfulEntries++;
                        entryOutcome = "success";
                    }
                    else
                    {
                        _existingEntries++;
                        entryOutcome = "existing";
                    }

                    if (_settings.Delete && allNew && reconstructed.Count == 0
                        && saved.Count == media.Count)
                    {
                        ProgressStage(ProgressTracker.Cleanup, null, true);
                        Engine.ThrowIfCancelled();
                        if (!snapshots.All(p => p.Unchanged()) || !saved.All(p => p.Unchanged()))
                        {
                            throw new IOException("Files changed during processing; original archive preserved.");
                        }

                        foreach (var part in snapshots)
                        {
                            File.Delete(part.Path);
                            Say("Archive removed after verification: " + Path.GetFileName(part.Path));
                        }
                    }
                }
                else
                {
                    var media = discInputs.First(m => Paths.Equals(m.Path, source));
                    string conversionRoot = entryRoot;
                    if (MediaFiles.TrackGroup(media.Path) is string group)
                    {
                        // A generated CUE references copies in temporary storage; originals stay untouched.
                        string tracksDirectory = Path.Combine(_workingDirectory, "tracks");
                        Directory.CreateDirectory(tracksDirectory);
                        IEnumerable<string> groupFiles = explicitQueue
                            ? Directory.GetFiles(Path.GetDirectoryName(source) ?? entryRoot)
                            : sources;
                        foreach (string track in groupFiles
                            .Where(p => Paths.Equals(MediaFiles.TrackGroup(p), group)))
                        {
                            FileSystemPaths.EnsureNoLinks(track);
                            string target = Path.Combine(tracksDirectory, Path.GetFileName(track));
                            if (!File.Exists(target))
                                CopyCancellable(track, target, Engine.Token);
                        }

                        var cues = MediaFiles.ReconstructTrackCues(
                            Directory.GetFiles(tracksDirectory), tracksDirectory);
                        if (cues.Count != 1)
                        {
                            throw new IOException("Unable to reconstruct track list.");
                        }

                        media = new DiscInput { Path = cues[0], CueText = File.ReadAllText(cues[0]) };
                        conversionRoot = tracksDirectory;
                        Say("Reconstructed CUE: pregaps and extra indices are unknown; originals preserved.");
                    }

                    pending = StartPrefetch(entries, i);
                    var output = await Convert(source, media, conversionRoot, 0, 1, 0,
                        new HashSet<string>(Paths)).ConfigureAwait(false);
                    if (output == null)
                    {
                        _existingEntries++;
                        entryOutcome = "existing";
                    }
                    else
                    {
                        _successfulEntries++;
                        entryOutcome = "success";
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // finally always calls EndEntryProbe once
                entryOutcome = "cancelled";
                Say("Conversion cancelled; original files preserved.");
                return 2;
            }
            catch (Exception ex)
            {
                entryOutcome = "failed";
                _failedEntries++;
                Say("ERROR: " + ex.Message);
            }
            finally
            {
                ProgressStage(ProgressTracker.Cleanup, null, true);
                ClearToolStage();
                EndEntryProbe();
                // Never delete the workspace under a still-running prefetch: cancel and
                // drain it first on every exit path (errors, Say failures, cancellation).
                if (prefetchedTask != null)
                {
                    if (!prefetchedTask.IsCompleted)
                    {
                        try { prefetchedCancel?.Cancel(); } catch (Exception) { }
                    }
                    try { await prefetchedTask.ConfigureAwait(false); } catch (Exception) { }
                }
                try { prefetchedCancel?.Dispose(); } catch (Exception) { }
                await CancelAndWaitProbeAsync(source).ConfigureAwait(false);
                bool cancelling = Engine.Token.IsCancellationRequested;
                if (cancelling) Say("Cancelando: limpando temporários da entrada...");
                try
                {
                    FileSystemPaths.DeleteWorkDirectory(_workingDirectory, _temporaryDirectory);
                    if (cancelling) Say("Cancelando: limpeza da entrada concluída.");
                }
                catch (Exception ex)
                {
                    Say("Warning: temporary cleanup: " + ex.Message);
                }

                _workingDirectory = null;
                Say("Lote " + (_settings.AutoDetectSystem ? "Auto" : _settings.Platform) + ": "
                    + (100.0 * (i + 1) / Math.Max(1,
                    entries.Count)).ToString("F1") + "% (" + (i + 1) + "/" + entries.Count
                    + ") | Successes: " + _successfulEntries + " | Existing: " + _existingEntries
                    + " | Errors: " + _failedEntries);
                ProgressEndEntry(entryOutcome);
            }
        }
        }
        catch (OperationCanceledException)
        {
            Say("Conversion cancelled; original files preserved.");
            return 2;
        }
        finally
        {
            try { probeAbort.Cancel(); } catch (Exception) { }
            await CancelAndWaitAllProbesAsync().ConfigureAwait(false);
            await CleanupPrefetchAsync(pending).ConfigureAwait(false);
            pending = null;
            try { probeAbort.Dispose(); } catch (Exception) { }
            CloseSessionLog();
        }

        if (_failedEntries > 0) return 1;
        // Pause requested during the final entry still reports the paused result.
        return Engine.PauseRequested ? 2 : 0;
    }

    public void Dispose() => CloseSessionLog();

    sealed class Prefetch
    {
        public int Index;
        public string WorkingDirectory = "";
        public Task Task;
        public List<FileSnapshot> Snapshots = new();
        public long Packed;
        public CancellationTokenSource Cancel = new();
    }

    // Controlled pre-extraction (depth 1): while entry i converts, entry i+1's archive is
    // extracted silently on one thread. Budget: a single extra dictionary window (the
    // configured cap) and one extra unpacked image on disk; CHDman threads are unchanged
    // and no second CHDman process is ever started. Best-effort: any failure to start is
    // ignored here and the entry is extracted normally at its turn; failures of the task
    // itself surface at that entry's turn inside its own try/catch.
    Prefetch StartPrefetch(List<(string Path, string Root)> entries, int currentIndex)
    {
        string working = null;
        CancellationTokenSource cancel = null;
        try
        {
            int next = currentIndex + 1;
            if (next >= entries.Count) return null;
            string nextSource = entries[next].Path;
            if (!MediaFiles.IsArchive(nextSource)) return null;
            if (Engine.Token.IsCancellationRequested) return null;
            if (Engine.PauseRequested) return null;
            var snapshots = ArchiveReader.GetVolumes(nextSource).Select(p => new FileSnapshot(p)).ToList();
            long packed = snapshots.Sum(p => p.Size);
            working = Path.Combine(_temporaryDirectory, "native-" + Guid.NewGuid().ToString("N"));
            string unpacked = Path.Combine(working, "unpacked");
            Directory.CreateDirectory(unpacked);
            cancel = CancellationTokenSource.CreateLinkedTokenSource(Engine.Token);
            var reader = new ArchiveReader(_ => { },
                (candidate, complete) => OnPrefetchedPartialFile(nextSource, packed, candidate, complete));
            Task task = Task.Run(() => reader.ExtractAsync(nextSource, unpacked, cancel.Token));
            return new Prefetch
            {
                Index = next, WorkingDirectory = working, Task = task,
                Snapshots = snapshots, Packed = packed, Cancel = cancel
            };
        }
        catch (Exception)
        {
            try { cancel?.Dispose(); } catch (Exception) { }
            if (working != null)
            {
                try { FileSystemPaths.DeleteWorkDirectory(working, _temporaryDirectory); }
                catch (Exception cleanupEx)
                {
                    try { CrashReporter.Write("Warning: temporary cleanup: " + cleanupEx.Message); }
                    catch (Exception) { }
                }
            }
            return null;
        }
    }

    async Task CleanupPrefetchAsync(Prefetch prefetch)
    {
        if (prefetch == null) return;
        bool cancelling = Engine.Token.IsCancellationRequested;
        try { prefetch.Cancel.Cancel(); } catch (Exception) { }
        if (cancelling) Say("Cancelando: interrompendo pré-extração...");
        try { await prefetch.Task.ConfigureAwait(false); } catch (Exception) { }
        try { prefetch.Cancel.Dispose(); } catch (Exception) { }
        try
        {
            FileSystemPaths.DeleteWorkDirectory(prefetch.WorkingDirectory, _temporaryDirectory);
            if (cancelling) Say("Cancelando: pré-extração encerrada e limpa.");
        }
        catch (Exception ex)
        {
            try { Say("Warning: temporary cleanup: " + ex.Message); }
            catch (Exception)
            {
                try { CrashReporter.Write("Warning: temporary cleanup: " + ex.Message); }
                catch (Exception) { }
            }
        }
    }
}
