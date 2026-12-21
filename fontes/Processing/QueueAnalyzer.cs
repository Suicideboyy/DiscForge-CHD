/// <summary>Content-based, side-effect-free queue analysis for the P1.0 file panel.</summary>
static class QueueAnalyzer
{
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    // Physical capacity of an 80-minute CD: 80 * 60 * 75 * 2048 bytes.
    public const long MaxCdBytes = 737_280_000;

    public static List<QueueItem> AnalyzeFolder(string root, string output, string tempFolder,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var items = new List<QueueItem>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return items;
        string fullRoot = Path.GetFullPath(root);
        var files = new List<string>();
        try
        {
            FileSystemPaths.EnsureNoLinks(fullRoot);
            CollectFiles(fullRoot, output, tempFolder, files, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { items.Add(Invalid(fullRoot, "", "Queue", 0, "Folder analysis: " + ex.Message)); return items; }
        files.Sort((a, b) => Paths.Compare(MediaFiles.NaturalSortKey(a), MediaFiles.NaturalSortKey(b)));

        var referenced = new HashSet<string>(Paths);
        foreach (string cue in files.Where(p => MediaFiles.Extension(p) == ".cue"))
        {
            token.ThrowIfCancellationRequested();
            string cueText = null;
            try { cueText = AnalysisIoGate.Run(() => File.ReadAllText(cue), token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
            QueueItem item = cueText != null
                ? AnalyzeDiscWithText(cue, fullRoot, cueText, token)
                : AnalyzeDisc(cue, fullRoot, token);
            if (cueText != null)
            {
                try
                {
                    foreach (string p in MediaFiles.ReadCueReferences(cueText, cue, fullRoot))
                        referenced.Add(p);
                }
                catch (Exception) { }
            }
            items.Add(item);
        }

        var trackGroups = new HashSet<string>(Paths);
        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested();
            string ext = MediaFiles.Extension(file);
            if (ext == ".cue" || referenced.Contains(file)) continue;
            if (MediaFiles.IsDiscImage(file))
            {
                QueueItem item;
                string group = MediaFiles.TrackGroup(file);
                if (group != null)
                {
                    if (!trackGroups.Add(group)) continue;
                    item = AnalyzeTrackGroup(file, fullRoot, token);
                }
                else
                {
                    item = AnalyzeDisc(file, fullRoot, token);
                }
                items.Add(item);
            }
            else if (MediaFiles.IsArchive(file))
            {
                items.Add(AnalyzeArchive(file, token));
            }
        }
        return items.OrderBy(i => MediaFiles.NaturalSortKey(i.Path), Paths).ToList();
    }

    public static List<QueueItem> AnalyzeFiles(IEnumerable<string> files, string output, string tempFolder,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var items = new List<QueueItem>();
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
                items.Add(Invalid(file, Path.GetFileName(file), "Disc", 0, "File not found."));
                continue;
            }
            string root = Path.GetDirectoryName(file) ?? "";
            try { FileSystemPaths.EnsureNoLinks(file); }
            catch (Exception ex)
            {
                items.Add(Invalid(file, Path.GetFileName(file), "Disc", 0, ex.Message));
                continue;
            }
            if (!MediaFiles.IsArchive(file) && !MediaFiles.IsDiscImage(file))
            {
                items.Add(Invalid(file, Path.GetFileName(file), "Unsupported", SafeLength(file), "Unsupported file type."));
                continue;
            }
            if (seenFiles.Add(file)) validFiles.Add(file);
        }

        var cueTexts = new Dictionary<string, string>(Paths);
        var referenced = CueReferences(validFiles, cueTexts);
        var groups = new HashSet<string>(Paths);
        foreach (string file in validFiles.OrderBy(MediaFiles.NaturalSortKey, Paths))
        {
            token.ThrowIfCancellationRequested();
            if (referenced.Contains(file)) continue;
            if (MediaFiles.Extension(file) == ".cue")
            {
                string cueRoot = Path.GetDirectoryName(file) ?? "";
                items.Add(cueTexts.TryGetValue(file, out string cueText)
                    ? AnalyzeDiscWithText(file, cueRoot, cueText, token)
                    : AnalyzeDisc(file, cueRoot, token));
                continue;
            }
            if (MediaFiles.IsArchive(file))
            {
                items.Add(AnalyzeArchive(file, token));
                continue;
            }
            string root = Path.GetDirectoryName(file) ?? "";
            string group = MediaFiles.TrackGroup(file);
            if (group != null)
            {
                if (!groups.Add(group)) continue;
                items.Add(AnalyzeTrackGroup(file, root, token));
            }
            else
            {
                items.Add(AnalyzeDisc(file, root, token));
            }
        }
        return items.OrderBy(i => MediaFiles.NaturalSortKey(i.Path), Paths).ToList();
    }

    /// <summary>
    /// Canonical files handed to the conversion engine: existing supported entries,
    /// without referenced CUE tracks or duplicate track-group members.
    /// </summary>
    public static List<string> CanonicalQueueFiles(IEnumerable<string> files,
        CancellationToken token = default)
    {
        var valid = new List<string>();
        var seenFiles = new HashSet<string>(Paths);
        foreach (string value in files)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(value)) continue;
            string file;
            try
            {
                file = Path.GetFullPath(value);
                if (!File.Exists(file)) continue;
                if (!MediaFiles.IsArchive(file) && !MediaFiles.IsDiscImage(file)) continue;
                FileSystemPaths.EnsureNoLinks(file);
            }
            catch (Exception) { continue; }
            if (seenFiles.Add(file)) valid.Add(file);
        }
        var referenced = CueReferences(valid);
        var groups = new HashSet<string>(Paths);
        var result = new List<string>();
        foreach (string file in valid.OrderBy(MediaFiles.NaturalSortKey, Paths))
        {
            token.ThrowIfCancellationRequested();
            if (referenced.Contains(file)) continue;
            string group = MediaFiles.TrackGroup(file);
            if (group != null && !groups.Add(group)) continue;
            result.Add(file);
        }
        return result;
    }

    public static HashSet<string> CueReferences(IEnumerable<string> files) =>
        CueReferences(files, null);

    internal static HashSet<string> CueReferences(IEnumerable<string> files, Dictionary<string, string> cueTexts)
    {
        var referenced = new HashSet<string>(Paths);
        foreach (string cue in files.Where(f => MediaFiles.Extension(f) == ".cue"))
        {
            try
            {
                string text = File.ReadAllText(cue);
                if (cueTexts != null) cueTexts[cue] = text;
                string root = Path.GetDirectoryName(cue) ?? "";
                foreach (string track in MediaFiles.ReadCueReferences(text, cue, root))
                    referenced.Add(track);
            }
            catch (Exception) { }
        }
        return referenced;
    }

    internal static void CollectFiles(string directory, string output, string temp, List<string> files,
        CancellationToken token)
    {
        string outputFull = string.IsNullOrWhiteSpace(output) ? "" : Path.GetFullPath(output);
        string tempFull = string.IsNullOrWhiteSpace(temp) ? "" : Path.GetFullPath(temp);
        CollectFilesCore(directory, outputFull, tempFull, files, token);
    }

    static void CollectFilesCore(string directory, string outputFull, string tempFull, List<string> files,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (string file in Directory.GetFiles(directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                FileSystemPaths.EnsureNoLinks(file);
                files.Add(file);
            }
            catch (Exception) { } // skip links/inaccessible entries without dropping the folder
        }
        foreach (string sub in Directory.GetDirectories(directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if ((outputFull.Length > 0 && Paths.Equals(sub, outputFull))
                    || (tempFull.Length > 0 && Paths.Equals(sub, tempFull))
                    || (outputFull.Length > 0 && FileSystemPaths.IsInside(sub, outputFull)))
                    continue;
                FileSystemPaths.EnsureNoLinks(sub);
                CollectFilesCore(sub, outputFull, tempFull, files, token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { } // skip unsafe/inaccessible subtree; keep sibling entries
        }
    }

    public static QueueItem AnalyzeDisc(string path, string root, CancellationToken token = default)
        => AnalysisIoGate.Run(() => AnalyzeDiscCore(path, root, token, null), token);

    internal static QueueItem AnalyzeDiscWithText(string path, string root, string cueText,
        CancellationToken token = default)
        => AnalysisIoGate.Run(() => AnalyzeDiscCore(path, root, token, cueText), token);

    static QueueItem AnalyzeDiscCore(string path, string root, CancellationToken token, string cueText)
    {
        token.ThrowIfCancellationRequested();
        string full = Path.GetFullPath(path);
        string ext = MediaFiles.Extension(full);
        var item = new QueueItem
        {
            Path = full, Root = root, Name = Path.GetFileName(full), Kind = "Disc",
            Format = FormatOf(full), Size = SafeLength(full)
        };
        try
        {
            if (!File.Exists(full))
            {
                item.Valid = false; item.DetailKey = "File not found."; return item;
            }
            if (ext == ".chd")
            {
                AnalyzeChd(item, token);
                return item;
            }
            AnalysisDiagnostics.DiscHeaderRead();
            if (ext == ".cue")
            {
                string text = cueText ?? File.ReadAllText(full);
                var refs = MediaFiles.ReadCueReferences(text, full, root);
                long total = 0;
                foreach (string p in refs)
                {
                    if (!File.Exists(p))
                    {
                        item.Valid = false; item.DetailKey = "Missing referenced track: " + Path.GetFileName(p); return item;
                    }
                    total += new FileInfo(p).Length;
                }
                item.Size = total;
                item.Media = "CD";
                item.Format = "CUE/BIN";
                var identity = SystemClassifier.DetectIdentity(full, text, root, false, token);
                item.System = identity.System;
                item.Serial = identity.Serial;
                item.OriginalSerial = identity.OriginalSerial;
                item.VolumeLabel = identity.VolumeLabel;
                if (item.System.Length == 0)
                {
                    item.Valid = false; item.DetailKey = "PS1/PS2 system not detected."; return item;
                }
                item.DetailKey = "Ready";
                return item;
            }
            int rawMode = MediaFiles.ReadRawMode(full);
            long length = item.Size;
            if (rawMode == 0 && (length <= 0 || length % 2048 != 0))
            {
                item.Valid = false; item.DetailKey = "Unrecognized sector layout."; return item;
            }
            var isoIdentity = SystemClassifier.DetectIdentity(full, null, root, false, token, rawMode);
            item.System = isoIdentity.System;
            item.Serial = isoIdentity.Serial;
            item.OriginalSerial = isoIdentity.OriginalSerial;
            item.VolumeLabel = isoIdentity.VolumeLabel;
            if (item.System.Length == 0)
            {
                item.Valid = false; item.DetailKey = "PS1/PS2 system not detected."; return item;
            }
            item.Media = DetectIsoMedia(item.System, rawMode, length);
            item.MediaAmbiguous = item.System == "PS2" && rawMode == 0 && length % 2048 == 0;
            if (item.Media.Length == 0)
            {
                item.Valid = false; item.DetailKey = "Unrecognized sector layout."; return item;
            }
            if (item.System == "PS1" && item.Media != "CD")
            {
                item.Valid = false; item.DetailKey = "PS1 accepts only CD."; return item;
            }
            return item;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            item.Valid = false;
            item.DetailKey = ex.Message;
            return item;
        }
    }

    /// <summary>
    /// Content-based media rule for 2048-byte images: raw 2352-byte discs and PS1
    /// are always CD; PS2 images fit on CD up to the physical 80-minute CD capacity.
    /// Manual media override covers atypical small DVD or oversized CD layouts.
    /// </summary>
    public static string DetectIsoMedia(string system, int rawMode, long length)
    {
        if (rawMode > 0 || system == "PS1") return "CD";
        if (length <= 0 || length % 2048 != 0) return "";
        return length > MaxCdBytes ? "DVD" : "CD";
    }

    internal static QueueItem AnalyzeTrackGroup(string path, string root, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string full = Path.GetFullPath(path);
        string group = MediaFiles.TrackGroup(full);
        if (group == null || !Directory.Exists(root)) return AnalyzeDisc(full, root, token);
        try
        {
            string baseName = Path.GetFileName(group);
            string directory = Path.GetDirectoryName(full) ?? root;
            var tracks = Directory.GetFiles(directory)
                .Select(p => new
                {
                    Path = p,
                    Number = int.TryParse(Regex.Match(Path.GetFileName(p),
                        @"(?i)\(Track\s+(\d+)\)\.bin$").Groups[1].Value,
                        out int number) ? number : int.MaxValue
                })
                .Where(t => Regex.IsMatch(Path.GetFileName(t.Path), "^" + Regex.Escape(baseName)
                    + @"\s*\(Track\s+\d+\)\.bin$", RegexOptions.IgnoreCase))
                .OrderBy(t => t.Number)
                .ThenBy(t => Path.GetFileName(t.Path), StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (tracks.Count == 0) return AnalyzeDisc(full, root, token);
            string representative = tracks[0].Path;
            var item = AnalyzeDisc(representative, root, token);
            item.Path = full;
            item.Name = baseName + " (BIN tracks)";
            item.Format = "BIN/CUE (reconstructed)";
            item.Media = "CD";
            item.Size = tracks.Sum(t => SafeLength(t.Path));
            int firstMode = MediaFiles.ReadRawMode(representative, MediaFiles.RawProbeSectors);
            if (firstMode != 1 && firstMode != 2)
            {
                item.Valid = false;
                item.DetailKey = "First track has no RAW data sector; original CUE required.";
            }
            return item;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return Invalid(full, Path.GetFileName(full), "Disc", SafeLength(full), ex.Message);
        }
    }

    static void AnalyzeChd(QueueItem item, CancellationToken token)
    {
        string info = ReadChdInfo(item.Path, token);
        token.ThrowIfCancellationRequested();
        if (info.Length == 0)
        {
            item.Valid = false; item.DetailKey = "CHD metadata unavailable."; return;
        }
        int version = (int)MediaFiles.ReadInfoNumber(info, "File Version");
        long unit = MediaFiles.ReadInfoNumber(info, "Unit Size");
        int hunk = (int)MediaFiles.ReadInfoNumber(info, "Hunk Size");
        item.Format = "CHD v" + (version > 0 ? version : 5);
        item.Media = unit == 2448 || Regex.IsMatch(info, @"CHT2|CHTR|CHCD") ? "CD"
            : unit == 2048 || info.Contains("DVD ", StringComparison.OrdinalIgnoreCase) ? "DVD" : "";
        if (item.Media.Length == 0)
        {
            item.Valid = false; item.DetailKey = "CHD type is not recognized as CD/DVD."; return;
        }
        item.DetailKey = "Ready";
    }

    static string ReadChdInfo(string path, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            AnalysisDiagnostics.ChdInfoRun();
            string tool = BundledTools.ResolveExecutable("chdman.exe");
            var start = new ProcessStartInfo(tool)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(tool) ?? ""
            };
            start.ArgumentList.Add("info");
            start.ArgumentList.Add("-i");
            start.ArgumentList.Add(path);
            using var process = Process.Start(start);
            if (process == null) return "";
            ChildProcessJob.Assign(process);
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            while (!process.WaitForExit(50))
            {
                if (token.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch (Exception) { }
                    try { process.WaitForExit(1000); } catch (Exception) { }
                    ObserveTasks(outputTask, errorTask);
                    token.ThrowIfCancellationRequested();
                }
            }
            var both = Task.WhenAll(outputTask, errorTask);
            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var completed = Task.WhenAny(both, Task.Delay(2000, waitCts.Token)).GetAwaiter().GetResult();
            try { waitCts.Cancel(); } catch (Exception) { }
            if (completed != both)
            {
                ObserveTasks(outputTask, errorTask);
                token.ThrowIfCancellationRequested();
                return "";
            }
            if (!both.IsCompletedSuccessfully) return "";
            string output = outputTask.Result;
            string error = errorTask.Result;
            return process.ExitCode == 0 ? output : output + "\n" + error;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return "";
        }
    }

    static void ObserveTasks(params Task[] tasks)
    {
        _ = Task.WhenAll(tasks).ContinueWith(t => _ = t.Exception,
            TaskContinuationOptions.OnlyOnFaulted);
    }

    public static QueueItem AnalyzeArchive(string path, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        string full = Path.GetFullPath(path);
        var item = new QueueItem
        {
            Path = full, Root = Path.GetDirectoryName(full) ?? "", Name = Path.GetFileName(full),
            Kind = "Archive", Format = FormatOf(full), Size = SafeLength(full), Valid = true,
            DetailKey = "Archive — detected during processing."
        };
        // Listing/name inspection is bounded and side-effect-free: no payload extraction
        // and no online requests. Header probing runs later only for the selected item.
        try
        {
            var probe = ArchiveInspector.InspectQuick(full,
                Path.Combine(Path.GetTempPath(), "discforge-queue-analysis"), token);
            token.ThrowIfCancellationRequested();
            if (!probe.Valid)
            {
                item.Valid = false;
                item.DetailKey = probe.Error;
                return item;
            }
            item.TitleHint = probe.TitleHint;
            item.Region = probe.RegionHint;
            item.Serial = probe.SerialHint;
            item.OriginalSerial = probe.OriginalSerialHint;
            item.Detection = probe.Detection;
            // 7z/solid archives are fully identified by names/listing; reopening them
            // later for a header probe would either duplicate reads or decompress a
            // large solid block, so no selection-time content probe is scheduled.
            if (!probe.HeaderProbeSupported) item.Probed = true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            item.Valid = false;
            item.DetailKey = ex.Message;
        }
        return item;
    }

    static QueueItem Invalid(string path, string name, string kind, long size, string detail) => new()
    {
        Path = path, Root = SafeDirectory(path), Name = string.IsNullOrEmpty(name) ? Path.GetFileName(path) : name,
        Kind = kind, Format = FormatOf(path), Size = size, Valid = false, DetailKey = detail
    };

    static string SafeDirectory(string path)
    {
        try { return Path.GetDirectoryName(Path.GetFullPath(path)) ?? ""; } catch (Exception) { return ""; }
    }

    static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; } catch (Exception) { return 0; }
    }

    static string FormatOf(string path)
    {
        string ext = MediaFiles.Extension(path);
        return ext.Length > 1 ? ext[1..].ToUpperInvariant() : "";
    }

    public static string FreeSpace(string destination, out long bytes)
    {
        bytes = 0;
        try
        {
            if (string.IsNullOrWhiteSpace(destination)) return "";
            string full = Path.GetFullPath(destination);
            string current = full;
            while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
            {
                string parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent)) break;
                current = parent;
            }
            string root = Path.GetPathRoot(full) ?? "";
            string drive = Directory.Exists(current) && current.Length > 0 ? Path.GetPathRoot(current) ?? root : root;
            if (string.IsNullOrEmpty(drive)) return "";
            var info = new DriveInfo(drive);
            if (!info.IsReady) return "";
            bytes = info.AvailableFreeSpace;
            return FormatSize(bytes);
        }
        catch (Exception)
        {
            return "";
        }
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return value.ToString(unit == 0 ? "N0" : "N1", CultureInfo.InvariantCulture) + " " + units[unit];
    }
}
