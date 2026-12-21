using System.IO.Compression;
using System.Text.Json;

/// <summary>Deterministic P1.7 audit regressions: media-specific profile validation,
/// concurrent engine guard, idempotent pause, session log close, event-driven
/// activity log, coalesced crash log, archive index sentinels and bounds, probe
/// budget, tool hash/probe cache, future-schema preferences, path mutex casing and
/// staged-path restoration.</summary>
static class P17Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "validation_engine": ValidationEngine(result, outputPath); break;
                case "logging_crash": LoggingCrash(result, outputPath); break;
                case "archive_index": ArchiveIndexEdges(result, outputPath); break;
                case "tools_preferences_staging": ToolsPreferencesStaging(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.7 self-test: " + testCase);
            }
            if (!(bool)result["passed"]) return 1;
            Write(outputPath, result);
            return 0;
        }
        catch (Exception ex)
        {
            result["passed"] = false;
            result["detail"] = ex.ToString();
            try { Write(outputPath, result); } catch (Exception) { }
            return 1;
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

    static byte[] BuildIso(string system, string serial)
    {
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
        sectors[pvd + 156] = 34;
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
        return sectors;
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

    static void ValidationEngine(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p17-validation");
        string input = Path.Combine(dir, "input");
        string output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
        string chdCache = Path.Combine(dir, "cache");
        string oldCache = Environment.GetEnvironmentVariable("CHDOPT_TEST_CACHE");
        string oldDelay = Environment.GetEnvironmentVariable("CHDOPT_TEST_EXTRACT_DELAY_MS");
        int oldChunk = ArchiveReader.TestChunkDelayMs;
        try
        {
            Environment.SetEnvironmentVariable("CHDOPT_TEST_CACHE", chdCache);

            // CD-only and DVD-only custom profiles validate only their applicable media.
            var cdOnly = new CustomConversionProfile
            {
                Id = EncoderProfiles.NewCustomId(), Name = "P17 CD only", Platform = "PS2",
                Media = "CD", Version = "v5", CdCodecs = "cdzs", CdHunk = 19584,
                DvdCodecs = "", DvdHunk = 0
            };
            Require(EncoderProfiles.ValidateCustomProfile(cdOnly).Length == 0,
                "CD-only custom profile rejected: " + EncoderProfiles.ValidateCustomProfile(cdOnly));
            var cdSettings = new EncoderSettings { Input = input, Output = output, ThreadsAuto = true };
            EncoderProfiles.ApplyCustomProfile(cdSettings, cdOnly);
            cdSettings.Validate();

            var badCd = cdOnly.Copy();
            badCd.Id = EncoderProfiles.NewCustomId();
            badCd.Name = "P17 bad CD";
            badCd.CdCodecs = "";
            Require(EncoderProfiles.ValidateCustomProfile(badCd).Length > 0,
                "invalid CD-only profile was accepted");
            var badCdSettings = new EncoderSettings { Input = input, Output = output, ThreadsAuto = true };
            EncoderProfiles.ApplyCustomProfile(badCdSettings, badCd);
            bool badCdRejected = false;
            try { badCdSettings.Validate(); } catch (Exception) { badCdRejected = true; }
            Require(badCdRejected, "invalid CD-only profile passed runtime validation");

            var dvdOnly = new CustomConversionProfile
            {
                Id = EncoderProfiles.NewCustomId(), Name = "P17 DVD only", Platform = "PS2",
                Media = "DVD", Version = "v5", CdCodecs = "", CdHunk = 0,
                DvdCodecs = "zstd", DvdHunk = 4096
            };
            Require(EncoderProfiles.ValidateCustomProfile(dvdOnly).Length == 0,
                "DVD-only custom profile rejected: " + EncoderProfiles.ValidateCustomProfile(dvdOnly));
            var dvdSettings = new EncoderSettings { Input = input, Output = output, ThreadsAuto = true };
            EncoderProfiles.ApplyCustomProfile(dvdSettings, dvdOnly);
            dvdSettings.Validate();
            var badDvd = dvdOnly.Copy();
            badDvd.Id = EncoderProfiles.NewCustomId();
            badDvd.Name = "P17 bad DVD";
            badDvd.DvdHunk = 2049;
            Require(EncoderProfiles.ValidateCustomProfile(badDvd).Length > 0,
                "invalid DVD-only profile was accepted");
            var ps1Dvd = dvdOnly.Copy();
            ps1Dvd.Platform = "PS1";
            Require(EncoderProfiles.ValidateCustomProfile(ps1Dvd).Length > 0,
                "PS1 DVD profile accepted");

            // Pause request writes the stop file once even when called repeatedly.
            string stop = Path.Combine(dir, "stop-test");
            long writesBefore = Engine.StopFileWrites;
            Engine.PrepareRun();
            Engine.StopFile = stop;
            for (int i = 0; i < 5; i++) Engine.RequestPause();
            Require(Engine.StopFileWrites == writesBefore + 1 && File.Exists(stop)
                && Engine.PauseRequested, "pause request was not idempotent");
            Engine.FinishPreparedRun();
            Engine.StopFile = null;
            File.Delete(stop);

            // Concurrent in-process Engine.Run must fail before touching shared state.
            string archive = Path.Combine(input, "ps1.zip");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                AddEntry(zip, "disc.iso", BuildIso("PS1", "SLUS-00701"));
            var runSettings = new EncoderSettings
            {
                Input = input, Output = output, ThreadsAuto = true,
                ChdmanPreference = ChdmanSelector.PreferenceAuto
            };
            EncoderProfiles.ApplyPreset(runSettings, EncoderProfileKind.Ps1Performance);
            runSettings.Input = input;
            runSettings.Output = output;
            runSettings.ThreadsAuto = true;
            ArchiveReader.TestChunkDelayMs = 120;
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<int> first = Task.Run(() => Engine.Run(runSettings, line =>
            {
                if (line.StartsWith("Entrada 1 /", StringComparison.Ordinal))
                    started.TrySetResult(true);
            }));
            Require(started.Task.Wait(TimeSpan.FromSeconds(15)), "first conversion did not start");
            bool guardRejected = false;
            try
            {
                var second = Engine.Run(runSettings, _ => { });
                second.GetAwaiter().GetResult();
            }
            catch (InvalidOperationException ex)
            {
                guardRejected = ex.Message.Contains("already running", StringComparison.OrdinalIgnoreCase);
            }
            Require(guardRejected, "concurrent Engine.Run was not rejected");
            int firstCode = first.GetAwaiter().GetResult();
            Require(firstCode == 0, "first conversion failed after rejected concurrent call: " + firstCode);
            Require(Directory.GetFiles(output, "*.chd").Length == 1, "conversion output missing");
            string sessionLog = Path.Combine(input, "temp", "log.txt");
            Require(File.Exists(sessionLog)
                && File.ReadAllText(sessionLog).Contains("Done:", StringComparison.Ordinal),
                "session conversion log missing");
            bool deleted = false;
            try
            {
                Directory.Delete(input, true);
                deleted = true;
            }
            catch (Exception ex)
            {
                throw new Exception("session log/workspace handle still open: " + ex.Message, ex);
            }
            Require(deleted, "input workspace could not be cleaned after conversion");

            result["passed"] = true;
            result["detail"] = "media-specific custom validation, idempotent pause, concurrent Engine.Run guard, "
                + "completed run and closed session log verified";
        }
        finally
        {
            ArchiveReader.TestChunkDelayMs = oldChunk;
            Environment.SetEnvironmentVariable("CHDOPT_TEST_CACHE", oldCache);
            Environment.SetEnvironmentVariable("CHDOPT_TEST_EXTRACT_DELAY_MS", oldDelay);
        }
    }

    static void LoggingCrash(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p17-logging");
        CrashReporter.ResetDiagnostics();
        string marker = "p17-crash-marker-" + Guid.NewGuid().ToString("N");
        for (int i = 0; i < 200; i++) CrashReporter.Write(marker + " " + i);
        Require(CrashReporter.OpenCount <= 1 && CrashReporter.PrunePasses == 0,
            "crash log reopened/pruned during burst: open=" + CrashReporter.OpenCount
            + " prune=" + CrashReporter.PrunePasses);
        string session = Directory.GetFiles(CrashReporter.LogDirectory, "session-*.log")
            .OrderByDescending(File.GetLastWriteTimeUtc).First();
        string ReadSession()
        {
            using var stream = new FileStream(session, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        string text = ReadSession();
        Require(text.Contains(marker + " 0", StringComparison.Ordinal)
            && text.Contains(marker + " 199", StringComparison.Ordinal),
            "crash log lines missing");
        CrashReporter.Write(new string('Z', 40000));
        string after = ReadSession();
        Require(after.Contains("[truncated]", StringComparison.Ordinal), "crash line cap missing");

        string logDir = Path.Combine(dir, "activity");
        int events = 0;
        using (var log = new ActivityLog(logDir))
        {
            log.EntryAdded += () => Interlocked.Increment(ref events);
            log.Add("same-line", LogSeverity.Info, "ctx");
            Require(events == 1, "EntryAdded did not fire for new entry");
            log.Add("same-line", LogSeverity.Info, "ctx");
            Require(events == 1 && log.SuppressedDuplicates == 1,
                "duplicate entry fired EntryAdded: events=" + events);
            log.Add("distinct-line", LogSeverity.Info, "ctx");
            Require(events == 2, "EntryAdded did not fire for distinct entry");
            for (int i = 0; i < 1200; i++)
                log.Add("burst-" + i, LogSeverity.Info, "burst");
            Require(log.Flush(15000), "activity log burst did not flush");
            Require(log.Count == 1202, "activity log count mismatch: " + log.Count);
            string fileText = log.ReadAllText();
            Require(fileText.Contains("burst-0", StringComparison.Ordinal)
                && fileText.Contains("burst-1199", StringComparison.Ordinal)
                && fileText.Contains("distinct-line", StringComparison.Ordinal),
                "activity log file incomplete");
            log.Close();
        }
        try { Directory.Delete(logDir, true); }
        catch (Exception ex) { throw new Exception("activity log file handle remained open: " + ex.Message, ex); }
        Require(!Directory.Exists(logDir), "activity log directory could not be removed");

        result["passed"] = true;
        result["detail"] = "single-open crash log with line cap, event-driven bounded activity log and closed handles";
    }

    static void ArchiveIndexEdges(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p17-archive-index");

        // Multipart archive: newly added next volume invalidates cached analysis.
        string mp = Path.Combine(dir, "mp");
        Directory.CreateDirectory(mp);
        string part1 = Path.Combine(mp, "Game.7z.001");
        File.WriteAllBytes(part1, new byte[] { 1, 2, 3 });
        string mpIndexPath = Path.Combine(dir, "mp-index.json");
        var mpIndex = AnalysisIndex.Load(mpIndexPath);
        AnalysisDiagnostics.Reset();
        var mpOutcome = IncrementalQueueAnalyzer.AnalyzeFolder(mp, "", "", mpIndex, "", false, null);
        Require(mpOutcome.CompletedEntries.Count == 1
            && mpOutcome.CompletedEntries[0].Dependencies.Any(d =>
                d.Path.EndsWith("Game.7z.002", StringComparison.OrdinalIgnoreCase) && d.Size < 0),
            "multipart missing-next-volume sentinel not recorded");
        mpIndex.Commit(mpOutcome.CompletedEntries, mpOutcome.RemovedPaths);
        Require(mpIndex.TryReuse(part1, out _), "unchanged multipart archive not reused");
        File.WriteAllBytes(Path.Combine(mp, "Game.7z.002"), new byte[] { 4, 5, 6 });
        Require(!mpIndex.TryReuse(part1, out _), "added multipart volume did not invalidate cached archive");

        // Track group: added next track invalidates; wrong first-track ordering is handled.
        string tracks = Path.Combine(dir, "tracks");
        Directory.CreateDirectory(tracks);
        string track1 = Path.Combine(tracks, "Game (Track 01).bin");
        string track2 = Path.Combine(tracks, "Game (Track 02).bin");
        File.WriteAllBytes(track1, BuildRawMode2(BuildIso("PS1", "SLUS-00702")));
        string trackIndexPath = Path.Combine(dir, "track-index.json");
        var trackIndex = AnalysisIndex.Load(trackIndexPath);
        var trackOutcome = IncrementalQueueAnalyzer.AnalyzeFolder(tracks, "", "", trackIndex, "", false, null);
        Require(trackOutcome.Items.Any(i => i.Valid && i.Serial == "SLUS-00702")
            && trackOutcome.CompletedEntries.Any(e => e.Dependencies.Any(d =>
                d.Path.EndsWith("Track 02).bin", StringComparison.OrdinalIgnoreCase) && d.Size < 0)),
            "track group sentinel/analysis missing: "
            + string.Join(";", trackOutcome.Items.Select(i => i.Name + ":" + i.Valid + ":" + i.Serial)));
        trackIndex.Commit(trackOutcome.CompletedEntries, trackOutcome.RemovedPaths);
        Require(trackIndex.TryReuse(track1, out _), "unchanged track group not reused");
        File.WriteAllBytes(track2, new byte[2352 * 4]);
        Require(!trackIndex.TryReuse(track1, out _), "added track did not invalidate cached track group");

        string orderDir = Path.Combine(dir, "order");
        Directory.CreateDirectory(orderDir);
        string order1 = Path.Combine(orderDir, "Order (Track 01).bin");
        string order2 = Path.Combine(orderDir, "Order (Track 02).bin");
        File.WriteAllBytes(order1, BuildRawMode2(BuildIso("PS1", "SLUS-00703")));
        File.WriteAllBytes(order2, new byte[2352 * 4]);
        var orderItem = QueueAnalyzer.AnalyzeTrackGroup(order2, orderDir, CancellationToken.None);
        Require(orderItem.Valid && orderItem.Serial == "SLUS-00703",
            "track group analyzed wrong member: " + orderItem.Valid + ":" + orderItem.Serial);

        // Removed-path cleanup is scoped to the analyzed folder, not unrelated index entries.
        string root = Path.Combine(dir, "folder");
        Directory.CreateDirectory(root);
        File.WriteAllBytes(Path.Combine(root, "One.iso"), BuildIso("PS1", "SLUS-00704"));
        var scopeIndex = AnalysisIndex.Load(Path.Combine(dir, "scope-index.json"));
        string outsideMissing = Path.Combine(dir, "other", "Gone.iso");
        scopeIndex.Commit(new[]
        {
            new AnalysisIndexEntry
            {
                Path = outsideMissing, Size = 1, Kind = "Disc", Valid = true,
                LastAccessUtcTicks = DateTime.UtcNow.Ticks
            }
        }, Array.Empty<string>());
        var scopeOutcome = IncrementalQueueAnalyzer.AnalyzeFolder(root, "", "", scopeIndex, "", false, null);
        Require(!scopeOutcome.RemovedPaths.Any(p => p.Equals(outsideMissing, StringComparison.OrdinalIgnoreCase)),
            "unrelated folder entry was removed");
        scopeIndex.Commit(scopeOutcome.CompletedEntries, scopeOutcome.RemovedPaths);
        Require(scopeIndex.Contains(outsideMissing), "unrelated missing entry was dropped");

        // Probe mutation for an absent entry is declined; oversized/reset index recovers bounded.
        var emptyIndex = AnalysisIndex.Load(Path.Combine(dir, "empty-index.json"));
        var probeOnly = new QueueItem
        {
            Path = Path.Combine(dir, "absent.iso"), Name = "absent.iso", Kind = "Archive", Valid = true
        };
        Require(!emptyIndex.UpdateFromProbe(probeOnly) && !emptyIndex.Contains(probeOnly.Path),
            "probe update inserted dependency-less entry");
        string oversized = Path.Combine(dir, "oversized.json");
        File.WriteAllText(oversized, new string('x', 5000));
        var oversizeIndex = AnalysisIndex.Load(oversized, maxEntries: 10, maxBytes: 4096);
        Require(oversizeIndex.WasRecovered && oversizeIndex.Count == 0,
            "oversized index not rejected/recovered");

        // Load-time trimming persists on the next commit.
        string trimPath = Path.Combine(dir, "trim.json");
        var trimWrite = AnalysisIndex.Load(trimPath, maxEntries: 10);
        var trimEntries = new List<AnalysisIndexEntry>();
        for (int i = 0; i < 4; i++)
        {
            string iso = Path.Combine(root, "trim-" + i + ".iso");
            File.WriteAllBytes(iso, BuildIso("PS1", "SLUS-0070" + (5 + i)));
            trimEntries.Add(AnalysisIndex.EntryFrom(new QueueItem
            {
                Path = iso, Name = Path.GetFileName(iso), Kind = "Disc", System = "PS1",
                Serial = "SLUS-0070" + (5 + i), Valid = true
            }, Array.Empty<string>(), false, DateTime.UtcNow.Ticks + i));
        }
        trimWrite.Commit(trimEntries, Array.Empty<string>());
        var trimLoad = AnalysisIndex.Load(trimPath, maxEntries: 2);
        Require(trimLoad.Count == 2, "load did not trim to max entries: " + trimLoad.Count);
        Require(trimLoad.Commit(Array.Empty<AnalysisIndexEntry>(), Array.Empty<string>()),
            "trimmed index was not rewritten");
        Require(AnalysisIndex.Load(trimPath, maxEntries: 2).Count == 2, "trimmed index reload mismatch");

        // Shared probe byte budget across CUE entries and candidates.
        string budgetZip = Path.Combine(dir, "budget.zip");
        using (var zip = ZipFile.Open(budgetZip, ZipArchiveMode.Create))
        {
            byte[] cue = new byte[32 * 1024];
            Encoding.ASCII.GetBytes("FILE \"x.iso\" BINARY\r\n  TRACK 01 MODE1/2048\r\n")
                .CopyTo(cue, 0);
            for (int i = 0; i < 20; i++) AddEntry(zip, "cue" + i.ToString("D2") + ".cue", cue);
            AddEntry(zip, "disc.iso", BuildIso("PS1", "SLUS-00701"));
        }
        var probe = ArchiveInspector.ProbeSelected(budgetZip, Path.Combine(dir, "probe-work"),
            CancellationToken.None);
        Require(ArchiveInspector.LastProbeBytesRead <= ArchiveInspector.MaxProbeBytes,
            "probe exceeded global byte budget: " + ArchiveInspector.LastProbeBytesRead);

        // Empty temp argument no longer breaks recursive folder analysis.
        string nested = Path.Combine(dir, "nested");
        Directory.CreateDirectory(Path.Combine(nested, "sub"));
        File.WriteAllBytes(Path.Combine(nested, "sub", "Nested.iso"), BuildIso("PS1", "SLUS-00710"));
        var nestedItems = QueueAnalyzer.AnalyzeFolder(nested, "", "");
        Require(nestedItems.Count == 1 && nestedItems[0].Valid && nestedItems[0].Serial == "SLUS-00710",
            "empty temp folder analysis failed: " + string.Join(";", nestedItems.Select(i => i.DetailKey)));

        // CUE with REM/comment lines between FILE and TRACK is identified.
        string cueDir = Path.Combine(dir, "cue-rem");
        Directory.CreateDirectory(cueDir);
        File.WriteAllBytes(Path.Combine(cueDir, "rem.bin"), BuildRawMode2(BuildIso("PS1", "SLUS-00711")));
        string cuePath = Path.Combine(cueDir, "rem.cue");
        File.WriteAllText(cuePath,
            "FILE \"rem.bin\" BINARY\r\nREM comment line\r\n  TRACK 01 MODE2/2352\r\n"
            + "    INDEX 01 00:00:00\r\n");
        var cueItem = QueueAnalyzer.AnalyzeDisc(cuePath, cueDir);
        Require(cueItem.Valid && cueItem.System == "PS1" && cueItem.Serial == "SLUS-00711",
            "CUE with REM comment not identified: " + cueItem.Valid + ":" + cueItem.DetailKey);

        result["passed"] = true;
        result["detail"] = "multipart/track sentinels, track order, scoped removal, probe idempotence, "
            + "load trim/oversize recovery, shared probe budget, empty temp and CUE REM verified";
    }

    static void ToolsPreferencesStaging(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p17-tools");
        string oldCache = Environment.GetEnvironmentVariable("CHDOPT_TEST_CACHE");
        string oldData = Environment.GetEnvironmentVariable("CHDOPT_DATA_ROOT");
        try
        {
            string cache = Path.Combine(dir, "cache");
            Environment.SetEnvironmentVariable("CHDOPT_TEST_CACHE", cache);
            BundledTools.ResetDiagnostics();
            BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceGenericX64 });
            var selection = BundledTools.Selection;
            long hashFirst = BundledTools.HashBytesRead;
            long probesFirst = BundledTools.ProbeRuns;
            Require(selection != null && selection.Variant == ChdmanVariant.GenericX64,
                "generic staging failed");
            BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceGenericX64 });
            Require(BundledTools.HashBytesRead == hashFirst && BundledTools.ProbeRuns == probesFirst,
                "second staging re-hashed/re-probed: bytes="
                + (BundledTools.HashBytesRead - hashFirst) + " probes="
                + (BundledTools.ProbeRuns - probesFirst));
            string generator = Path.Combine(BundledTools.Tools, BundledTools.GenericResourceName);
            long size = new FileInfo(generator).Length;
            File.WriteAllBytes(generator, new byte[size]);
            File.SetLastWriteTimeUtc(generator, DateTime.UtcNow.AddSeconds(5));
            BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceGenericX64 });
            string actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(generator)));
            Require(actual.Equals(BundledTools.GenericSha256, StringComparison.OrdinalIgnoreCase),
                "corrupted cached tool was not restored");

            // Future-schema preferences are backed up, not silently overwritten.
            string prefsPath = Path.Combine(dir, "preferences.json");
            string future = "{\"SchemaVersion\":3,\"Input\":\"C:\\\\future\",\"FutureField\":123}";
            File.WriteAllText(prefsPath, future);
            var prefs = AppPreferences.LoadOrNew(prefsPath, out bool existed, out bool migrated,
                out string error);
            string backup = prefsPath + ".unsupported-v3.json";
            Require(existed && !migrated && error.Contains("newer", StringComparison.OrdinalIgnoreCase)
                && prefs.Input == "" && File.Exists(backup) && File.ReadAllText(backup) == future,
                "future schema handling mismatch: " + error);

            // Single-instance mutex ignores Windows path casing.
            Environment.SetEnvironmentVariable("CHDOPT_DATA_ROOT", Path.Combine(dir, "CaseRoot"));
            string mutexA = AppPaths.InstanceMutexName;
            Environment.SetEnvironmentVariable("CHDOPT_DATA_ROOT",
                Path.Combine(dir, "caseroot").ToUpperInvariant());
            string mutexB = AppPaths.InstanceMutexName;
            Require(mutexA == mutexB, "mutex name differs only by path case");

            // Longest-first staged path restoration does not corrupt longer prefixes.
            string workDir = Path.Combine(dir, "staging-ação");
            Directory.CreateDirectory(workDir);
            string stagedInput = Path.Combine(workDir, "input.bin");
            File.WriteAllText(stagedInput, "x");
            string outA = Path.Combine(dir, "outA");
            string outB = Path.Combine(dir, "outB");
            Directory.CreateDirectory(outA);
            Directory.CreateDirectory(outB);
            string destA = Path.Combine(outA, "game.bin");
            string destB = Path.Combine(outB, "game.bin2");
            using (var staged = StagedInvocation.Prepare("chdman.exe", new[]
                   {
                       "extractcd", "-i", stagedInput, "-o", destA, "-ob", destB
                   }, workDir))
            {
                string stagedOutA = staged.Arguments[4];
                string stagedOutB = staged.Arguments[6];
                Require(stagedOutA.EndsWith("game.bin", StringComparison.OrdinalIgnoreCase)
                    && stagedOutB.EndsWith("game.bin2", StringComparison.OrdinalIgnoreCase),
                    "staging did not map expected output names");
                string restored = staged.RestorePaths(stagedOutA + " | " + stagedOutB);
                Require(restored.Contains(destB, StringComparison.OrdinalIgnoreCase)
                    && !restored.Contains(destA + "2", StringComparison.OrdinalIgnoreCase),
                    "staged path prefix restoration corrupted longer path: " + restored);
            }

            result["passed"] = true;
            result["detail"] = "tool hash/probe cache and corruption recovery, future-schema backup, "
                + "case-insensitive mutex and longest-first staged path restoration verified";
        }
        finally
        {
            Environment.SetEnvironmentVariable("CHDOPT_TEST_CACHE", oldCache);
            Environment.SetEnvironmentVariable("CHDOPT_DATA_ROOT", oldData);
        }
    }
}
