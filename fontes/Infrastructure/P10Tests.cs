using System.Text.Json;

/// <summary>Deterministic non-graphical P1.0 self-tests used by the permanent Python suite.</summary>
static class P10Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "profiles": Profiles(result); break;
                case "manual": Manual(result); break;
                case "profile_persistence": ProfilePersistence(outputPath, result); break;
                case "first_run": FirstRun(outputPath, result); break;
                case "log_pipeline": LogPipeline(outputPath, result); break;
                case "compat": Compat(result); break;
                case "tool_streams": ToolStreams(outputPath, result); break;
                case "media_detection": MediaDetection(result); break;
                default: throw new ArgumentException("Unknown P1.0 self-test: " + testCase);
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

    static Dictionary<string, object> Variant(ProfileVariant v) => v == null ? null : new Dictionary<string, object>
    {
        ["command"] = v.Command,
        ["chdVersion"] = v.ChdVersion,
        ["codecs"] = v.Codecs,
        ["hunk"] = v.Hunk,
        ["usesWrapper"] = v.UsesWrapper
    };

    static void Profiles(Dictionary<string, object> result)
    {
        var audit = EncoderProfiles.CatalogAudit();
        if (!audit.Ok) throw new Exception("Catalog audit failed: " + audit.Detail);
        var list = new List<Dictionary<string, object>>();
        foreach (var def in EncoderProfiles.All)
        {
            var entry = new Dictionary<string, object>
            {
                ["id"] = def.Id, ["name"] = def.NameKey, ["description"] = def.DescriptionKey,
                ["verify"] = def.Verify, ["threadsAuto"] = def.ThreadsAuto,
                ["legacyWarning"] = def.LegacyWarning, ["manual"] = def.IsManual,
                ["cd"] = Variant(def.Cd), ["dvd"] = Variant(def.Dvd)
            };
            var cd = EncoderProfiles.ResolvePreview(def.Kind, MediaKind.CD);
            entry["effectiveCd"] = new Dictionary<string, object>
            {
                ["command"] = cd.Command, ["chdVersion"] = cd.ChdVersion,
                ["codecs"] = cd.Codecs, ["hunk"] = cd.Hunk,
                ["threadsAuto"] = cd.ThreadsAuto, ["verify"] = cd.Verify,
                ["usesWrapper"] = cd.UsesWrapper
            };
            if (def.Dvd != null || def.IsManual)
            {
                var dvd = EncoderProfiles.ResolvePreview(def.Kind, MediaKind.DVD);
                entry["effectiveDvd"] = new Dictionary<string, object>
                {
                    ["command"] = dvd.Command, ["chdVersion"] = dvd.ChdVersion,
                    ["codecs"] = dvd.Codecs, ["hunk"] = dvd.Hunk,
                    ["threadsAuto"] = dvd.ThreadsAuto, ["verify"] = dvd.Verify,
                    ["usesWrapper"] = dvd.UsesWrapper
                };
            }
            list.Add(entry);
        }
        result["passed"] = true;
        result["detail"] = "6 profiles exact";
        result["profiles"] = list;
    }

    static void Manual(Dictionary<string, object> result)
    {
        var s = new EncoderSettings();
        EncoderProfiles.SetManualSettings(s, "PS2", "Auto", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s) != "") throw new Exception("valid manual rejected");
        if (s.Threads != Math.Max(1, MachineInfo.LogicalProcessors)) throw new Exception("auto threads mismatch");
        var eff = EncoderProfiles.Resolve(s, MediaKind.CD);
        if (eff.Command != "createcd" || eff.ChdVersion != 5 || eff.Hunk != 19584 || eff.Codecs != "cdzs")
            throw new Exception("manual CD resolution mismatch");
        var effDvd = EncoderProfiles.Resolve(s, MediaKind.DVD);
        if (effDvd.Command != "createdvd" || effDvd.Hunk != 4096 || effDvd.Codecs != "zstd")
            throw new Exception("manual DVD resolution mismatch");

        EncoderProfiles.SetManualSettings(s, "PS2", "Auto", "v5", "cdzs,bad", "zstd", 19584, 4096, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s).Length == 0) throw new Exception("invalid codec accepted");
        EncoderProfiles.SetManualSettings(s, "PS2", "Auto", "v5", "cdzs", "lzma,zstd,zlib,flac,huff", 19584, 4096, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s).Length == 0) throw new Exception("five codecs accepted");
        EncoderProfiles.SetManualSettings(s, "PS2", "CD", "v5", "cdzs", "zstd", 2449, 4096, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s).Length == 0) throw new Exception("invalid CD hunk accepted");
        EncoderProfiles.SetManualSettings(s, "PS2", "DVD", "v5", "cdzs", "zstd", 19584, 2049, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s).Length == 0) throw new Exception("invalid DVD hunk accepted");
        EncoderProfiles.SetManualSettings(s, "PS1", "DVD", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s).Length == 0) throw new Exception("PS1 DVD media accepted");
        // Manual v4 must expose the real wrapper behavior regardless of codec/hunk UI values.
        EncoderProfiles.SetManualSettings(s, "PS2", "Auto", "v4", "bad", "bad", 9999, 9999, true, 1, 0);
        if (EncoderProfiles.ValidateManual(s) != "") throw new Exception("manual v4 rejected");
        var v4cd = EncoderProfiles.Resolve(s, MediaKind.CD);
        var v4dvd = EncoderProfiles.Resolve(s, MediaKind.DVD);
        if (!v4cd.UsesWrapper || v4cd.ChdVersion != 4 || v4cd.Hunk != 9792
            || !v4dvd.UsesWrapper || v4dvd.ChdVersion != 4 || v4dvd.Hunk != 2048)
            throw new Exception("manual v4 wrapper resolution mismatch");
        // Manual thread count bounds.
        EncoderProfiles.SetManualSettings(s, "PS2", "CD", "v5", "cdzs", "zstd", 19584, 4096, false, 1, 1);
        if (s.Threads != 1 || EncoderProfiles.ValidateManual(s) != "") throw new Exception("manual thread count failed");
        result["passed"] = true;
        result["detail"] = "manual validation/resolution exact";
    }

    static string WorkDir(string outputPath, string name)
    {
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void ProfilePersistence(string outputPath, Dictionary<string, object> result)
    {
        string dir = WorkDir(outputPath, "p10-prefs");
        string path = Path.Combine(dir, "preferences.json");
        bool existed, migrated;
        string error;
        var fresh = AppPreferences.LoadOrNew(path, out existed, out migrated, out error);
        if (existed || fresh.Input != "" || fresh.Output != "" || fresh.DeleteOriginal
            || fresh.Profile != "" || fresh.SchemaVersion != 2 || error != "")
            throw new Exception("fresh defaults are not empty/safe");
        var p = new AppPreferences
        {
            Input = Path.Combine(dir, "games"), Output = Path.Combine(dir, "out"),
            Profile = EncoderProfiles.IdPs1Smallest, Language = "pt-BR",
            ManualPlatform = "Auto", ManualMedia = "CD", ManualVersion = "v5",
            ManualCdCodecs = "cdlz,cdzl", ManualDvdCodecs = "zstd",
            ManualCdHunk = 2448, ManualDvdHunk = 4096, ManualThreadsAuto = false, ManualThreads = 2,
            LogFilter = "Warnings", LogAutoScroll = false, LogHeight = 310
        };
        AppPreferences.Save(path, p);
        var loaded = AppPreferences.LoadOrNew(path, out existed, out migrated, out error);
        if (!existed || migrated || error != "" || loaded.Input != p.Input || loaded.Output != p.Output
            || loaded.Profile != p.Profile || loaded.Language != "pt-BR"
            || loaded.ManualPlatform != "Auto" || loaded.ManualMedia != "CD"
            || loaded.ManualCdCodecs != "cdlz,cdzl" || loaded.ManualCdHunk != 2448
            || loaded.ManualThreadsAuto || loaded.ManualThreads != 2
            || loaded.LogFilter != "Warnings" || loaded.LogAutoScroll || loaded.LogHeight != 310
            || loaded.DeleteOriginal)
            throw new Exception("preferences round trip mismatch");
        // Legacy migration from the previous schema (no SchemaVersion/Output/Profile).
        string legacyPath = Path.Combine(dir, "legacy.json");
        File.WriteAllText(legacyPath,
            "{\"Input\":\"" + p.Input.Replace("\\", "\\\\")
            + "\",\"ChdmanPath\":\"\",\"Language\":\"en\",\"AutoDetectSystem\":false,"
            + "\"LegacyCompatibility\":true,\"Platform\":\"PS1\",\"Cd\":\"cdlz,cdzl\","
            + "\"Dvd\":\"zstd,flac\",\"CdHunk\":2448,\"DvdHunk\":8192,\"Threads\":3,"
            + "\"ThreadsAuto\":false,\"Online\":false}");
        var legacy = AppPreferences.LoadOrNew(legacyPath, out existed, out migrated, out error);
        if (!existed || !migrated || legacy.Profile != EncoderProfiles.IdLegacyV4
            || legacy.SchemaVersion != 2 || legacy.DeleteOriginal
            || !legacy.Output.EndsWith("otimizados", StringComparison.OrdinalIgnoreCase)
            || legacy.ManualPlatform != "PS1" || legacy.ManualCdCodecs != "cdlz,cdzl"
            || legacy.ManualDvdCodecs != "zstd,flac" || legacy.ManualCdHunk != 2448
            || legacy.ManualDvdHunk != 8192 || legacy.ManualThreads != 3
            || legacy.ManualThreadsAuto || legacy.Online)
            throw new Exception("legacy preferences migration mismatch");
        var missing = AppPreferences.MissingPaths(loaded);
        if (missing.Count != 2) throw new Exception("missing paths not reported");
        result["passed"] = true;
        result["detail"] = "fresh defaults, atomic save/load, manual/visual prefs, legacy migration and missing paths OK";
    }

    static void FirstRun(string outputPath, Dictionary<string, object> result)
    {
        string dir = WorkDir(outputPath, "p10-first-run");
        string path = Path.Combine(dir, "preferences.json");
        var fresh = AppPreferences.LoadOrNew(path, out bool existed, out _, out _);
        if (existed) throw new Exception("first run unexpectedly existed");
        if (fresh.Input.Length != 0 || fresh.Output.Length != 0)
            throw new Exception("first run has example/personal paths");
        if (fresh.DeleteOriginal) throw new Exception("first run enabled original deletion");
        if (fresh.ManualCdHunk != 19584 || fresh.ManualDvdHunk != 4096)
            throw new Exception("manual defaults mismatch");
        if (AppPreferences.MissingPaths(fresh).Count != 0)
            throw new Exception("first run reported missing paths");
        fresh.Input = Path.Combine(dir, "does-not-exist");
        fresh.Output = Path.Combine(dir, "also-missing", "out");
        if (AppPreferences.MissingPaths(fresh).Count != 2)
            throw new Exception("missing restored paths not reported");
        result["passed"] = true;
        result["detail"] = "first run empty paths, delete off, defaults safe; missing paths reported";
    }

    static void LogPipeline(string outputPath, Dictionary<string, object> result)
    {
        string dir = WorkDir(outputPath, "p10-log");
        var log = new ActivityLog(dir);
        if (log.FilePath.Length == 0) throw new Exception("log file path absent");
        var entries = new List<ActivityEntry>();
        entries.Add(log.Add("Starting conversion · PS2: Performance · Generic x64", LogSeverity.Step, "PS2: Performance · Generic x64 · disc.iso"));
        entries.Add(log.Add("Input 1 / 1: disc.iso", null, "PS2: Performance · Generic x64 · disc.iso"));
        entries.Add(log.Add("Compressing: Example", null, "PS2: Performance · Generic x64 · disc.iso"));
        entries.Add(log.Add("Warning: synthetic warning", null, "PS2: Performance · Generic x64 · disc.iso"));
        entries.Add(log.Add("ERROR: synthetic failure", null, "PS2: Performance · Generic x64 · disc.iso"));
        entries.Add(log.Add("Done: Example | CHD v5 | 123 bytes", null, "PS2: Performance · Generic x64 · disc.iso"));
        if (entries.Any(e => e == null || e.Time == default || e.Sequence == 0))
            throw new Exception("log entry timestamp/sequence missing");
        if (entries[0].Severity != LogSeverity.Step || entries[2].Severity != LogSeverity.Step
            || entries[3].Severity != LogSeverity.Warning || entries[4].Severity != LogSeverity.Error
            || entries[5].Severity != LogSeverity.Success)
            throw new Exception("severity classification mismatch");
        if (log.Snapshot("Errors").Any(e => e.Severity != LogSeverity.Error))
            throw new Exception("error filter failed");
        if (log.Snapshot("Warnings").Count != 2)
            throw new Exception("warning filter failed");
        if (!log.ExportTo(Path.Combine(dir, "export-errors.txt"), "Errors")
            || File.ReadAllText(Path.Combine(dir, "export-errors.txt")).Contains("Warning:"))
            throw new Exception("filtered export failed");
        // Bounded UI buffer and complete file log under a burst.
        var burstWatch = Stopwatch.StartNew();
        for (int i = 0; i < ActivityLog.RingCapacity + 500; i++)
        {
            if (i == 0) log.Add("burst-first-line", LogSeverity.Info, "ctx");
            else if (i == ActivityLog.RingCapacity + 499) log.Add("burst-last-line", LogSeverity.Info, "ctx");
            else log.Add("burst " + i, LogSeverity.Info, "ctx");
        }
        if (burstWatch.ElapsedMilliseconds > 5000)
            throw new Exception("burst Add blocked the caller for " + burstWatch.ElapsedMilliseconds + " ms");
        if (log.Count != ActivityLog.RingCapacity)
            throw new Exception("ring buffer not bounded: " + log.Count);
        if (log.LastSequence != ActivityLog.RingCapacity + 506)
            throw new Exception("sequence mismatch: " + log.LastSequence);
        var visible = log.Snapshot("All", ActivityLog.VisibleCapacity);
        if (visible.Count != ActivityLog.VisibleCapacity || visible[^1].Text != "burst-last-line")
            throw new Exception("visible buffer bound/order mismatch");
        if (!log.Flush(15000))
            throw new Exception("background log writer did not flush in time");
        string exportAll = log.ExportText("All");
        if (!exportAll.Contains("burst-first-line") || !exportAll.Contains("burst-last-line")
            || !exportAll.Contains("[ERROR]"))
            throw new Exception("complete file log/export missing records");
        string fileText = log.ReadAllText();
        if (!fileText.Contains("burst-first-line") || !fileText.Contains("Warning: synthetic warning"))
            throw new Exception("complete activity file missing records");
        if (!Regex.IsMatch(fileText, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} \[(INFO|STEP|OK|WARN|ERROR)\]"))
            throw new Exception("timestamp/severity format missing");
        long seqBefore = log.LastSequence;
        int countBefore = log.Count;
        log.Add("duplicate-check-policy", LogSeverity.Info, "ctx");
        log.Add("duplicate-check-policy", LogSeverity.Info, "ctx");
        if (log.LastSequence != seqBefore + 1 || log.Count != countBefore
            || log.SuppressedDuplicates != 1)
            throw new Exception("consecutive duplicate suppression failed");
        log.Close();
        string blocker = Path.Combine(dir, "blocked-dir");
        File.WriteAllText(blocker, "not a directory");
        using (var broken = new ActivityLog(blocker))
        {
            if (!broken.WriterFailed || broken.WriterError.Length == 0 || broken.FilePath.Length != 0)
                throw new Exception("log open failure not surfaced");
            if (broken.Flush(200)) throw new Exception("failed log writer reported flush success");
        }
        result["passed"] = true;
        result["detail"] = "severity/filter/export/ring bound/non-blocking writer/file completeness/timestamps/dedupe/open-failure OK";
        result["file"] = log.FilePath;
    }

    static void MediaDetection(Dictionary<string, object> result)
    {
        long halfGb = 500L * 1024 * 1024;
        long maxCd = QueueAnalyzer.MaxCdBytes;
        if (QueueAnalyzer.DetectIsoMedia("PS1", 0, halfGb) != "CD")
            throw new Exception("large PS1 CD misclassified");
        if (QueueAnalyzer.DetectIsoMedia("PS2", 0, halfGb) != "CD")
            throw new Exception("PS2 CD 500 MiB misclassified");
        if (QueueAnalyzer.DetectIsoMedia("PS2", 0, maxCd) != "CD")
            throw new Exception("PS2 CD at 80-minute capacity misclassified");
        if (QueueAnalyzer.DetectIsoMedia("PS2", 0, maxCd + 2048) != "DVD")
            throw new Exception("PS2 image beyond CD capacity not DVD");
        if (QueueAnalyzer.DetectIsoMedia("PS2", 2, maxCd + 2048) != "CD")
            throw new Exception("raw 2352 MODE2 image not CD");
        if (QueueAnalyzer.DetectIsoMedia("PS2", 0, 2049) != "")
            throw new Exception("non-sector layout accepted");
        if (QueueAnalyzer.DetectIsoMedia("PS1", 1, maxCd * 2) != "CD")
            throw new Exception("PS1 raw image not CD");
        result["passed"] = true;
        result["detail"] = $"capacity boundary {maxCd} bytes; PS1 always CD, PS2 <= capacity CD, > capacity DVD, raw CD";
    }

    static void ToolStreams(string outputPath, Dictionary<string, object> result)
    {
        BundledTools.Stage();
        string dir = WorkDir(outputPath, "p10-tool-streams");
        var reports = new List<string>();
        var runner = new ToolRunner(line => { lock (reports) reports.Add(line); }, () => dir);
        reports.Clear();
        var stdout = runner.RunAsync("chdman.exe", new[] { "listtemplates" }, false).GetAwaiter().GetResult();
        if (stdout.Code != 0 || string.IsNullOrWhiteSpace(stdout.Text))
            throw new Exception("stdout capture failed: rc=" + stdout.Code + " text=" + stdout.Text?.Length);
        if (!reports.Any(l => l.StartsWith("Tool stdout:")))
            throw new Exception("listtemplates stdout was not forwarded to operational log");
        string missing = Path.Combine(dir, "does-not-exist.chd");
        reports.Clear();
        var info = runner.RunAsync("chdman.exe", new[] { "info", "-i", missing }, false).GetAwaiter().GetResult();
        if (info.Code == 0)
            throw new Exception("info failure missing");
        if (!reports.Any(l => (l.StartsWith("Tool stderr:") || l.StartsWith("Tool stdout:"))
            && Regex.IsMatch(l, @"(?i)(error|unable|failed|no such|cannot|invalid)")))
            throw new Exception("non-progress tool failure output was not forwarded to the operational log: "
                + string.Join(" | ", reports.Take(5)));
        if (reports.Count > 102)
            throw new Exception("non-progress tool output exceeded log bound: " + reports.Count);
        reports.Clear();
        var verify = runner.RunAsync("chdman.exe", new[] { "verify", "-i", missing }, true).GetAwaiter().GetResult();
        if (verify.Code == 0 || string.IsNullOrWhiteSpace(verify.Text))
            throw new Exception("verify failure text missing");
        if (!reports.Any(l => (l.StartsWith("Tool stderr:") || l.StartsWith("Tool stdout:"))
            && Regex.IsMatch(l, @"(?i)(error|unable|failed|no such|cannot|invalid)")))
            throw new Exception("progress tool failure output was not forwarded to the operational log: "
                + string.Join(" | ", reports.Take(5)));
        if (reports.Count > 102)
            throw new Exception("progress tool output exceeded log bound: " + reports.Count);
        // Bounded forwarding under a real >100-line stdout and stderr burst.
        string helper = Path.Combine(BundledTools.Tools, "tool-stream-test.exe");
        try
        {
            string cmdExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
            File.Copy(cmdExe, helper, true);
            reports.Clear();
            var burst = runner.RunAsync("tool-stream-test.exe", new[]
            {
                "/d", "/c", "for /L %i in (1,1,130) do @(echo out%i & echo err%i 1>&2)"
            }, true).GetAwaiter().GetResult();
            int outReported = reports.Count(l => l.StartsWith("Tool stdout:"));
            int errReported = reports.Count(l => l.StartsWith("Tool stderr:"));
            if (outReported != 100 || errReported != 100
                || reports.Count(l => !l.StartsWith("Etapa:")) != 200)
                throw new Exception($"tool log line cap mismatch stdout={outReported} stderr={errReported} total={reports.Count}");
            if (!burst.Text.Contains("out130") || !burst.Text.Contains("err130"))
                throw new Exception("ProcessResult lost output beyond log cap");
        }
        finally
        {
            try { if (File.Exists(helper)) File.Delete(helper); } catch (Exception) { }
        }
        result["passed"] = true;
        result["detail"] = $"stdout/stderr captured and forwarded (progress false/true), 100+100 cap, full ProcessResult ({reports.Count} reports, rc={info.Code})";
    }

    static QueueItem Item(string system, string media, string name = "disc.iso", bool ambiguous = false) => new()
    {
        Name = name, System = system, Media = media, Valid = true, Path = name, MediaAmbiguous = ambiguous
    };

    static void Compat(Dictionary<string, object> result)
    {
        var ps1 = new List<QueueItem> { Item("PS1", "CD") };
        var ps2cd = new List<QueueItem> { Item("PS2", "CD") };
        var ps2dvd = new List<QueueItem> { Item("PS2", "DVD") };
        var mixed = new List<QueueItem> { Item("PS1", "CD"), Item("PS2", "DVD") };
        if (EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps1Performance, ps1).Blocked)
            throw new Exception("PS1 profile blocked PS1 item");
        if (!EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps1Performance, ps2dvd).Blocked)
            throw new Exception("PS1 profile accepted PS2 DVD");
        var ps1Suggestion = EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps1Performance, ps2cd);
        if (ps1Suggestion.RecommendationId != EncoderProfiles.IdPs2Performance)
            throw new Exception("PS1 profile did not recommend PS2 performance for PS2 item");
        if (!EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps2Performance, ps1).Blocked)
            throw new Exception("PS2 profile accepted PS1");
        var mixedPs2 = EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps2Performance, mixed);
        var mixedPs1 = EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps1Performance, mixed);
        if (mixedPs2.RecommendationId != EncoderProfiles.IdManual
            || mixedPs1.RecommendationId != EncoderProfiles.IdManual)
            throw new Exception("mixed PS1+PS2 batch did not recommend Manual for both profiles");
        if (EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps2Performance, ps2cd).Blocked
            || EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps2Performance, ps2dvd).Blocked)
            throw new Exception("PS2 profile rejected PS2 CD/DVD");
        if (EncoderProfiles.CheckCompatibility(EncoderProfileKind.LegacyV4, mixed).Blocked)
            throw new Exception("legacy profile rejected mixed CD/DVD batch");
        if (EncoderProfiles.SuggestProfile(ps1) != EncoderProfileKind.Ps1Performance
            || EncoderProfiles.SuggestProfile(ps2cd) != EncoderProfileKind.Ps2Performance
            || EncoderProfiles.SuggestProfile(mixed) != EncoderProfileKind.Manual)
            throw new Exception("profile suggestion mismatch");
        var manual = new EncoderSettings();
        EncoderProfiles.SetManualSettings(manual, "PS1", "Auto", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (!EncoderProfiles.CheckCompatibility(EncoderProfileKind.Manual, ps2cd, manual).Blocked)
            throw new Exception("manual PS1 accepted PS2");
        EncoderProfiles.SetManualSettings(manual, "Auto", "CD", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (!EncoderProfiles.CheckCompatibility(EncoderProfileKind.Manual, ps2dvd, manual).Blocked)
            throw new Exception("manual CD media accepted DVD");
        // Ambiguous PS2 2048 ISO may be forced to DVD manually, fixed CD media may not.
        var ambiguousCd = new List<QueueItem> { Item("PS2", "CD", "small.iso", ambiguous: true) };
        EncoderProfiles.SetManualSettings(manual, "PS2", "DVD", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (EncoderProfiles.CheckCompatibility(EncoderProfileKind.Manual, ambiguousCd, manual).Blocked)
            throw new Exception("manual DVD override rejected ambiguous PS2 ISO");
        EncoderProfiles.SetManualSettings(manual, "PS2", "DVD", "v5", "cdzs", "zstd", 19584, 4096, true, 1, 0);
        if (!EncoderProfiles.CheckCompatibility(EncoderProfileKind.Manual, ps1, manual).Blocked)
            throw new Exception("manual DVD override accepted fixed PS1 CD");
        var check = EncoderProfiles.CheckCompatibility(EncoderProfileKind.Ps1Performance, mixed);
        if (check.Code != "ps1-profile-mismatch" || check.RecommendationId != EncoderProfiles.IdManual)
            throw new Exception("mixed recommendation mismatch");
        result["passed"] = true;
        result["detail"] = "PS1/PS2/CD/DVD/manual/legacy compatibility and suggestions OK";
    }
}
