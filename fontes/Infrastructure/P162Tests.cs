using System.IO.Compression;
using System.Text.Json;

/// <summary>Deterministic non-graphical P1.6.2 self-tests: persistent technical
/// analysis index, incremental reuse/new/modified/removed handling, CUE/BIN and
/// multipart volume dependencies, corruption/version recovery, bounds, cancellation,
/// single-flight I/O gate and no-content-read reuse.</summary>
static class P162Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "index_lifecycle": IndexLifecycle(result, outputPath); break;
                case "index_recovery_bounds": IndexRecoveryBounds(result, outputPath); break;
                case "analysis_gate_cancel": AnalysisGateCancel(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.6.2 self-test: " + testCase);
            }
            if (!(bool)result["passed"]) return 1;
            return 0;
        }
        catch (Exception ex)
        {
            result["passed"] = false;
            result["detail"] = ex.ToString();
            try { Write(outputPath, result); } catch (Exception) { }
            return 1;
        }
        finally
        {
            if ((bool)result["passed"])
            {
                try { Write(outputPath, result); } catch (Exception) { }
            }
        }
    }

    static void Write(string path, Dictionary<string, object> value)
    {
        string full = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, JsonSerializer.Serialize(value, Indented), new UTF8Encoding(false));
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static string WorkDir(string outputPath, string name)
    {
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void WriteLe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value; buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16); buffer[offset + 3] = (byte)(value >> 24);
    }

    static void WriteBe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24); buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8); buffer[offset + 3] = (byte)value;
    }

    static byte[] BuildIso(string system, string serial, long sizeBytes = 65536)
    {
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
        sectors[pvd + 156] = 34;
        Encoding.ASCII.GetBytes("TESTDISC").CopyTo(sectors, pvd + 40);
        WriteLe32(sectors, pvd + 158, 18);
        WriteBe32(sectors, pvd + 162, 18);
        WriteLe32(sectors, pvd + 166, 2048);
        WriteBe32(sectors, pvd + 170, 2048);
        int term = 17 * 2048;
        sectors[term] = 255;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, term + 1);
        sectors[term + 6] = 1;
        string boot = system == "PS2" ? "BOOT2 = cdrom0:\\" : "BOOT = cdrom:\\";
        string[] parts = serial.Split('-');
        string code = parts[0] + "_" + parts[1][..3] + "." + parts[1][3..];
        byte[] cnf = Encoding.ASCII.GetBytes(boot + code + ";1\r\n");
        byte[] name = Encoding.ASCII.GetBytes("SYSTEM.CNF;1");
        int recLen = 33 + name.Length;
        if (recLen % 2 != 0) recLen++;
        int root = 18 * 2048;
        sectors[root] = (byte)recLen;
        WriteLe32(sectors, root + 2, 19);
        WriteBe32(sectors, root + 6, 19);
        WriteLe32(sectors, root + 10, cnf.Length);
        WriteBe32(sectors, root + 14, cnf.Length);
        sectors[root + 28] = 1;
        sectors[root + 32] = (byte)name.Length;
        Array.Copy(name, 0, sectors, root + 33, name.Length);
        Array.Copy(cnf, 0, sectors, 19 * 2048, cnf.Length);
        if (sizeBytes <= sectors.Length) return sectors;
        using var ms = new MemoryStream();
        ms.Write(sectors);
        ms.SetLength(sizeBytes);
        return ms.ToArray();
    }

    static byte[] BuildRawMode2(byte[] iso, int sectors = 32)
    {
        using var raw = new MemoryStream();
        for (int lba = 0; lba < sectors; lba++)
        {
            byte[] sector = new byte[2352];
            for (int i = 1; i <= 10; i++) sector[i] = 0xFF;
            sector[15] = 2;
            Array.Copy(iso, lba * 2048, sector, 24, 2048);
            raw.Write(sector);
        }
        return raw.ToArray();
    }

    static void AddEntry(ZipArchive zip, string name, byte[] data)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var stream = entry.Open();
        stream.Write(data, 0, data.Length);
    }

    static QueueAnalysisOutcome AnalyzeFolder(string folder, AnalysisIndex index, string priority = "",
        Action<QueueAnalysisLogEvent> log = null, CancellationToken token = default) =>
        IncrementalQueueAnalyzer.AnalyzeFolder(folder, Path.Combine(folder, "out"),
            Path.Combine(folder, "temp"), index, priority, false, log, token);

    static void RequireNoContentReads(string where)
    {
        Require(AnalysisDiagnostics.ContentReads == 0,
            where + ": unchanged analysis performed content reads: "
            + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot()));
    }

    static void IndexLifecycle(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p162-index");
        string folder = Path.Combine(dir, "games");
        Directory.CreateDirectory(folder);
        string iso = Path.Combine(folder, "Disc One.iso");
        File.WriteAllBytes(iso, BuildIso("PS1", "SLUS-00594"));
        string zip = Path.Combine(folder, "Archive Two (Europe).zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            AddEntry(archive, "SLUS-20001.iso", BuildIso("PS2", "SLUS-20001"));
        byte[] isoCue = BuildIso("PS1", "SLUS-00003");
        string cue = Path.Combine(folder, "Cue Game (USA).cue");
        string track = Path.Combine(folder, "Cue Game (USA) (Track 01).bin");
        File.WriteAllBytes(track, BuildRawMode2(isoCue));
        File.WriteAllText(cue,
            "FILE \"Cue Game (USA) (Track 01).bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n");

        string indexPath = Path.Combine(dir, "DiscForge CHD", "analysis-index.json");
        var index = AnalysisIndex.Load(indexPath);
        var events = new List<QueueAnalysisLogEvent>();
        AnalysisDiagnostics.Reset();
        var first = AnalyzeFolder(folder, index, log: e => { lock (events) events.Add(e); });
        Require(first.Total == 3 && first.Reused == 0 && first.NewCount == 3
            && first.ModifiedCount == 0 && first.Items.Count == 3,
            "first incremental analysis stats mismatch: "
            + $"{first.Total}/{first.Reused}/{first.NewCount}/{first.ModifiedCount}/{first.Items.Count}");
        Require(first.Items.Any(i => i.Name == "Disc One.iso" && i.Serial == "SLUS-00594" && i.System == "PS1")
            && first.Items.Any(i => i.Name == "Archive Two (Europe).zip" && i.Serial == "SLUS-20001"
                && i.Valid && i.TitleHint == "Archive Two")
            && first.Items.Any(i => i.Name == "Cue Game (USA).cue" && i.Serial == "SLUS-00003"
                && i.Format == "CUE/BIN"),
            "first analysis identification missing: "
            + string.Join("; ", first.Items.Select(i => i.Name + ":" + i.System + ":" + i.Serial)));
        Require(AnalysisDiagnostics.ArchiveOpens == 1 && AnalysisDiagnostics.DiscHeaderReads == 2,
            "first analysis read counters unexpected: "
            + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot()));
        Require(events.Count(e => e.Kind == "file-start") == 3
            && events.Count(e => e.Kind == "file-done") == 3
            && events.Count(e => e.Kind == "plan") == 1,
            "analysis log events missing");
        Require(index.Commit(first.CompletedEntries, first.RemovedPaths), "index was not saved");
        Require(File.Exists(indexPath) && new FileInfo(indexPath).Length < 32 * 1024,
            "analysis index missing or not compact: "
            + (File.Exists(indexPath) ? new FileInfo(indexPath).Length.ToString() : "missing"));
        Require(first.CompletedEntries.Any(e => e.Path.Equals(cue, StringComparison.OrdinalIgnoreCase)
            && e.Dependencies.Any(d => d.Path.Equals(track, StringComparison.OrdinalIgnoreCase))),
            "CUE dependency on BIN track was not recorded");

        // Reopen from disk: every unchanged item is reused without opening content or rewriting the index.
        index = AnalysisIndex.Load(indexPath);
        Require(!index.WasRecovered && !index.WasResetForVersion && index.Count == 3,
            "persisted index reload mismatch: count=" + index.Count);
        AnalysisDiagnostics.Reset();
        var indexStamp = File.GetLastWriteTimeUtc(indexPath);
        var second = AnalyzeFolder(folder, index);
        Require(second.Reused == 3 && second.NewCount == 0 && second.ModifiedCount == 0
            && second.RemovedCount == 0 && second.CompletedEntries.Count == 0 && !second.IndexChanged,
            "unchanged reopen was not fully reused: "
            + $"{second.Reused}/{second.NewCount}/{second.ModifiedCount}/{second.RemovedCount}");
        RequireNoContentReads("unchanged reopen");
        Require(AnalysisDiagnostics.IndexReused == 3, "reuse counter mismatch");
        Require(!index.Commit(second.CompletedEntries, second.RemovedPaths)
            && File.GetLastWriteTimeUtc(indexPath) == indexStamp,
            "unchanged reopen rewrote the analysis index");
        Require(second.Items.Any(i => i.Serial == "SLUS-00594")
            && second.Items.Any(i => i.Serial == "SLUS-20001")
            && second.Items.Any(i => i.Serial == "SLUS-00003"),
            "reused items lost technical identification");

        // New file: only the new file is analyzed; unchanged files are reused.
        string added = Path.Combine(folder, "New Game (USA).zip");
        using (var archive = ZipFile.Open(added, ZipArchiveMode.Create))
            AddEntry(archive, "SLUS-00002.iso", BuildIso("PS1", "SLUS-00002"));
        AnalysisDiagnostics.Reset();
        var third = AnalyzeFolder(folder, index);
        Require(third.Reused == 3 && third.NewCount == 1 && third.ModifiedCount == 0
            && third.Items.Any(i => i.Name == "New Game (USA).zip" && i.Serial == "SLUS-00002")
            && AnalysisDiagnostics.ArchiveOpens == 1 && AnalysisDiagnostics.DiscHeaderReads == 0,
            "new-file incremental analysis mismatch: "
            + $"{third.Reused}/{third.NewCount}/{third.ModifiedCount} reads="
            + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot()));
        Require(index.Commit(third.CompletedEntries, third.RemovedPaths), "new entry not committed");

        // Modified ISO: same path, new content/mtime; only that file is analyzed.
        File.WriteAllBytes(iso, BuildIso("PS1", "SLUS-00009"));
        File.SetLastWriteTimeUtc(iso, DateTime.UtcNow.AddSeconds(10));
        AnalysisDiagnostics.Reset();
        var fourth = AnalyzeFolder(folder, index);
        Require(fourth.Reused == 3 && fourth.NewCount == 0 && fourth.ModifiedCount == 1
            && fourth.Items.Any(i => i.Name == "Disc One.iso" && i.Serial == "SLUS-00009")
            && AnalysisDiagnostics.DiscHeaderReads == 1 && AnalysisDiagnostics.ArchiveOpens == 0,
            "modified ISO analysis mismatch: "
            + $"{fourth.Reused}/{fourth.ModifiedCount} reads="
            + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot()));
        Require(index.Commit(fourth.CompletedEntries, fourth.RemovedPaths), "modified entry not committed");

        // Modified associated BIN track invalidates and reanalyzes only the CUE item.
        File.SetLastWriteTimeUtc(track, DateTime.UtcNow.AddSeconds(10));
        AnalysisDiagnostics.Reset();
        var fifth = AnalyzeFolder(folder, index);
        Require(fifth.ModifiedCount == 1 && fifth.Reused == 3
            && fifth.ModifiedPaths.Single().Equals(cue, StringComparison.OrdinalIgnoreCase)
            && AnalysisDiagnostics.DiscHeaderReads == 1 && AnalysisDiagnostics.ArchiveOpens == 0,
            "modified CUE/BIN dependency was not reanalyzed incrementally: "
            + $"{fifth.Reused}/{fifth.ModifiedCount} modified={string.Join(",", fifth.ModifiedPaths)} "
            + "reads=" + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot()));
        index.Commit(fifth.CompletedEntries, fifth.RemovedPaths);

        // Removed file: reference removed, other files still reused.
        File.Delete(zip);
        AnalysisDiagnostics.Reset();
        var sixth = AnalyzeFolder(folder, index);
        Require(sixth.RemovedCount == 1 && sixth.RemovedPaths.Single().Equals(zip, StringComparison.OrdinalIgnoreCase)
            && sixth.Reused == 3 && sixth.NewCount == 0 && sixth.ModifiedCount == 0,
            "removed file incremental mismatch: " + string.Join(",", sixth.RemovedPaths));
        RequireNoContentReads("removed-only refresh");
        Require(index.Commit(sixth.CompletedEntries, sixth.RemovedPaths), "removal not committed");
        var reloaded = AnalysisIndex.Load(indexPath);
        Require(!reloaded.Contains(zip) && !reloaded.WasRecovered,
            "removed reference still present after reopen");

        // Missing CUE track: invalid result is cached and then reused without reads.
        File.Delete(track);
        AnalysisDiagnostics.Reset();
        var seventh = AnalyzeFolder(folder, reloaded);
        Require(seventh.ModifiedCount == 1
            && seventh.Items.Any(i => i.Name == "Cue Game (USA).cue" && !i.Valid),
            "missing CUE track not marked invalid: " + seventh.ModifiedCount);
        reloaded.Commit(seventh.CompletedEntries, seventh.RemovedPaths);
        AnalysisDiagnostics.Reset();
        var eighth = AnalyzeFolder(folder, reloaded);
        Require(eighth.Reused == 3 && eighth.ModifiedCount == 0
            && eighth.Items.Any(i => i.Name == "Cue Game (USA).cue" && !i.Valid),
            "cached invalid CUE result was not reused");
        RequireNoContentReads("cached invalid CUE reuse");

        // Multipart volume dependency: changing part 2 invalidates the main archive entry.
        string volumesDir = Path.Combine(dir, "volumes");
        Directory.CreateDirectory(volumesDir);
        string part1 = Path.Combine(volumesDir, "Game.7z.001");
        string part2 = Path.Combine(volumesDir, "Game.7z.002");
        File.WriteAllBytes(part1, new byte[] { 1, 2, 3 });
        File.WriteAllBytes(part2, new byte[] { 4, 5, 6 });
        var volumes = ArchiveReader.GetVolumes(part1).ToList();
        Require(volumes.Count == 2, "multipart volumes not resolved: " + volumes.Count);
        var volumeIndex = AnalysisIndex.Load(Path.Combine(dir, "volume-index.json"));
        var fake = new QueueItem
        {
            Path = part1, Root = volumesDir, Name = "Game.7z.001", Kind = "Archive",
            Format = "7Z", Size = 3, Valid = true, Serial = "SLUS-20001", Detection = "test"
        };
        var volumeEntry = AnalysisIndex.EntryFrom(fake, volumes, false);
        Require(volumeEntry.Dependencies.Count == 2, "multipart dependency count mismatch");
        Require(volumeIndex.Commit(new[] { volumeEntry }, Array.Empty<string>()),
            "volume index not committed");
        var volumeReload = AnalysisIndex.Load(Path.Combine(dir, "volume-index.json"));
        Require(volumeReload.TryReuse(part1, out _), "unchanged multipart archive not reused");
        File.WriteAllBytes(part2, new byte[] { 4, 5, 6, 7 });
        File.SetLastWriteTimeUtc(part2, DateTime.UtcNow.AddSeconds(10));
        Require(!volumeReload.TryReuse(part1, out _) && volumeReload.Contains(part1),
            "modified multipart volume did not invalidate main archive");

        result["passed"] = true;
        result["detail"] = "index persisted/reused with zero content reads, new/modified/removed "
            + "incremental, CUE/BIN + multipart volume dependencies, missing CUE cached invalid; "
            + "counters=" + JsonSerializer.Serialize(AnalysisDiagnostics.Snapshot());
    }

    static void IndexRecoveryBounds(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p162-recovery");
        string corruptionPath = Path.Combine(dir, "corrupt.json");
        File.WriteAllText(corruptionPath, "{not valid json !!!");
        var corrupt = AnalysisIndex.Load(corruptionPath);
        Require(corrupt.WasRecovered && corrupt.LoadError.Length > 0 && corrupt.Count == 0,
            "corrupt index was not recovered as empty");
        string versionPath = Path.Combine(dir, "version.json");
        File.WriteAllText(versionPath, "{\"v\":999,\"a\":\"old\",\"e\":[]}");
        var oldVersion = AnalysisIndex.Load(versionPath);
        Require(oldVersion.WasResetForVersion && oldVersion.Count == 0,
            "analyzer/schema version mismatch did not reset index");
        string nullFieldsPath = Path.Combine(dir, "null-fields.json");
        File.WriteAllText(nullFieldsPath,
            "{\"v\":1,\"a\":\"" + AnalysisIndex.CurrentAnalyzerVersion + "\",\"e\":[{\"p\":\""
            + Path.Combine(dir, "null.iso").Replace("\\", "\\\\")
            + "\",\"s\":1,\"k\":null,\"se\":null,\"dk\":null,\"dep\":[null]}]}");
        var sanitized = AnalysisIndex.Load(nullFieldsPath);
        Require(!sanitized.WasRecovered && sanitized.Count == 1
            && sanitized.Peek(Path.Combine(dir, "null.iso"))?.ToQueueItem() is { Kind: "Disc", DetailKey: "Ready" },
            "valid JSON with null fields was not sanitized safely");

        // Recovery writes a valid index after a completed scan.
        string folder = Path.Combine(dir, "games");
        Directory.CreateDirectory(folder);
        string iso = Path.Combine(folder, "Recover.iso");
        File.WriteAllBytes(iso, BuildIso("PS1", "SLUS-00594"));
        var recovered = AnalysisIndex.Load(corruptionPath);
        var outcome = AnalyzeFolder(folder, recovered);
        Require(recovered.Commit(outcome.CompletedEntries, outcome.RemovedPaths),
            "recovered index was not rewritten");
        var reloaded = AnalysisIndex.Load(corruptionPath);
        Require(!reloaded.WasRecovered && reloaded.Count == 1 && reloaded.Contains(iso),
            "recovered index did not reload cleanly");

        // Bounded entries.
        string boundPath = Path.Combine(dir, "bound.json");
        var bounded = AnalysisIndex.Load(boundPath, maxEntries: 2, maxBytes: 1024 * 1024);
        var entries = new List<AnalysisIndexEntry>();
        for (int i = 0; i < 6; i++)
        {
            string file = Path.Combine(folder, "bound-" + i + ".iso");
            File.WriteAllBytes(file, new byte[] { (byte)i });
            entries.Add(new AnalysisIndexEntry
            {
                Path = file, Size = 1, LastWriteUtcTicks = File.GetLastWriteTimeUtc(file).Ticks,
                Kind = "Disc", System = "PS1", Serial = "SLUS-0059" + i, Valid = true,
                LastAccessUtcTicks = DateTime.UtcNow.Ticks + i
            });
        }
        bounded.Commit(entries, Array.Empty<string>());
        var boundedReload = AnalysisIndex.Load(boundPath, maxEntries: 2, maxBytes: 1024 * 1024);
        Require(boundedReload.Count <= 2 && boundedReload.Count == 2,
            "entry bound not enforced: " + boundedReload.Count);

        // Bounded file bytes: long fields force pruning until the JSON fits.
        string bytesPath = Path.Combine(dir, "bytes.json");
        var byteBound = AnalysisIndex.Load(bytesPath, maxEntries: 100, maxBytes: 4096);
        var bigEntries = new List<AnalysisIndexEntry>();
        for (int i = 0; i < 30; i++)
        {
            string file = Path.Combine(folder, "bytes-" + i + ".iso");
            File.WriteAllBytes(file, new byte[] { (byte)i });
            bigEntries.Add(new AnalysisIndexEntry
            {
                Path = file, Size = 1, LastWriteUtcTicks = File.GetLastWriteTimeUtc(file).Ticks,
                Kind = "Archive", System = "PS2", Media = "DVD", Serial = "SLUS-2" + i.ToString("D4"),
                TitleHint = new string('x', 120) + i, Detection = new string('y', 120),
                Valid = true, LastAccessUtcTicks = DateTime.UtcNow.Ticks + i
            });
        }
        byteBound.Commit(bigEntries, Array.Empty<string>());
        long bytes = new FileInfo(bytesPath).Length;
        Require(bytes <= 4096 && bytes > 0, "byte bound not enforced: " + bytes);
        var byteReload = AnalysisIndex.Load(bytesPath, maxEntries: 100, maxBytes: 4096);
        Require(byteReload.Count >= 1 && byteReload.Count < 30,
            "byte-bound pruning count unexpected: " + byteReload.Count);

        result["passed"] = true;
        result["detail"] = "corrupt/version recovery, clean rewrite, entry bound=2, "
            + "byte bound <=4096 with pruning";
    }

    static void AnalysisGateCancel(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p162-gate");
        string folder = Path.Combine(dir, "games");
        Directory.CreateDirectory(folder);
        for (int i = 0; i < 3; i++)
            File.WriteAllBytes(Path.Combine(folder, "Gate " + i + ".zip"), new byte[] { 1, 2, 3 });

        // Single-flight/reentrant gate: concurrent callers never overlap.
        AnalysisDiagnostics.Reset();
        int inside = 0, overlap = 0;
        var tasks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            AnalysisIoGate.Run(() =>
            {
                if (Interlocked.Increment(ref inside) > 1) Interlocked.Increment(ref overlap);
                Thread.Sleep(30);
                Interlocked.Decrement(ref inside);
            });
        })).ToArray();
        Task.WaitAll(tasks);
        Require(overlap == 0 && AnalysisIoGate.MaxConcurrent == 1 && AnalysisIoGate.Active == 0,
            "analysis I/O gate allowed concurrent reads: max=" + AnalysisIoGate.MaxConcurrent
            + " overlap=" + overlap);

        // Cancellation during analysis returns no outcome and leaves the index unchanged.
        string indexPath = Path.Combine(dir, "cancel-index.json");
        var index = AnalysisIndex.Load(indexPath);
        using var cts = new CancellationTokenSource();
        int starts = 0;
        bool canceled = false;
        try
        {
            IncrementalQueueAnalyzer.AnalyzeFolder(folder, "", "", index, "", false, ev =>
            {
                if (ev.Kind == "file-start" && Interlocked.Increment(ref starts) == 1)
                    cts.Cancel();
            }, cts.Token);
        }
        catch (OperationCanceledException) { canceled = true; }
        Require(canceled, "canceled analysis did not throw OperationCanceledException");
        Require(index.Count == 0 && !File.Exists(indexPath),
            "canceled/incomplete analysis was persisted: count=" + index.Count);

        // Pre-canceled token never reads content or writes index.
        AnalysisDiagnostics.Reset();
        using var pre = new CancellationTokenSource();
        pre.Cancel();
        bool preCanceled = false;
        try { AnalyzeFolder(folder, index, token: pre.Token); }
        catch (OperationCanceledException) { preCanceled = true; }
        Require(preCanceled && AnalysisDiagnostics.ContentReads == 0 && !File.Exists(indexPath),
            "pre-canceled analysis read content or wrote index");

        result["passed"] = true;
        result["detail"] = "I/O gate maxConcurrent=1, cancellation leaves index unchanged/unwritten, "
            + "pre-canceled token performs no content reads";
    }
}
