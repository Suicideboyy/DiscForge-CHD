using System.IO.Compression;
using System.Text.Json;

/// <summary>P1.8 regressions: enlarged 200% details metadata layout helpers,
/// icon font fallback/DPI metrics, complete-cycle and queue progress model,
/// engine progress transitions/pause/cancel/completion, log stages/colours,
/// centralized versioning and 2.8.0 DEV 10-topic changelog.</summary>
static class P18Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "details_icons": DetailsIcons(result); break;
                case "progress_model": ProgressModel(result); break;
                case "progress_engine": ProgressEngine(result, outputPath); break;
                case "log_flow": LogFlow(result, outputPath); break;
                case "version_changelog": VersionChangelog(result); break;
                default: throw new ArgumentException("Unknown P1.8 self-test: " + testCase);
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

    static byte[] BuildIso(string system, string serial, int extraBytes = 0)
    {
        int size = 32 * 2048 + extraBytes;
        byte[] sectors = new byte[size];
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
        for (int i = 32 * 2048; i < sectors.Length; i++)
            sectors[i] = (byte)((i * 37 + (i >> 8) * 11) & 0xFF);
        return sectors;
    }

    static string CreateZipWithIso(string zipPath, string system, string serial, int extraBytes)
    {
        byte[] iso = BuildIso(system, serial, extraBytes);
        using var stream = File.Create(zipPath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(serial + ".iso", CompressionLevel.Fastest);
        using var output = entry.Open();
        output.Write(iso, 0, iso.Length);
        return zipPath;
    }

    static void DetailsIcons(Dictionary<string, object> result)
    {
        var info = new GameInfo
        {
            Title = "P18 Viewer Title", Serial = "SLUS-00001", OriginalSerial = "SLUS-00001",
            System = "PS1", Type = "CD", Region = "NTSC-U", VolumeLabel = "P18VOL",
            Year = "1998", ReleaseDate = "1998-05-01", Developer = "Studio", Publisher = "Publisher",
            Languages = "English", Genre = "Action", Revision = "1.1", DiscNumber = "1",
            MetadataProvider = "PSX Data Center", MetadataConfidence = "exact",
            CoverProvider = "xlenore/psx-covers", Status = "READY",
            CurrentFormat = "CHD v5", SourceFormat = "ISO",
            SourceSize = 1048576, CurrentSize = 524288,
            Source = "PRIVATE_PATH_SHOULD_NOT_APPEAR", CoverUrl = "https://private.invalid/cover"
        };
        var rows = CoverViewerInfo.BuildRows(info);
        var map = rows.ToDictionary(r => r.LabelKey, r => r.Value);
        foreach (string key in new[]
        {
            "Title", "Serial", "Platform", "Region", "Volume label", "Released", "Year",
            "Developer", "Publisher", "Languages", "Media type", "Revision", "Disc", "Genre",
            "Metadata source", "Confidence", "Cover source", "Status", "Current format",
            "Source format", "Original size", "CHD size"
        })
            Require(map.ContainsKey(key) && map[key].Length > 0, "viewer metadata missing " + key);
        string joined = string.Join("|", rows.SelectMany(r => new[] { r.LabelKey, r.Value }));
        Require(!joined.Contains("PRIVATE_PATH") && !joined.Contains("private.invalid"),
            "viewer exposed private path/URL");

        var enlarged = CoverViewerInfo.DisplaySize(640, 480);
        Require(enlarged.Scale == 2.0 && enlarged.Width == 1280 && enlarged.Height == 960,
            "default cover zoom is not 200% with preserved aspect ratio");
        var custom = CoverViewerInfo.DisplaySize(640, 480, 1.5);
        Require(custom.Width == 960 && custom.Height == 720, "custom zoom aspect mismatch");
        Require(CoverViewerInfo.GridColumns(900) == 3
            && CoverViewerInfo.GridColumns(480) == 3
            && CoverViewerInfo.GridColumns(479) == 2
            && CoverViewerInfo.GridColumns(300) == 2
            && CoverViewerInfo.GridColumns(299) == 1, "metadata grid reflow columns mismatch");

        Require(AppIcons.ResolveFontFamilyForTest(p => p.EndsWith("SegoeIcons.ttf", StringComparison.OrdinalIgnoreCase))
            == "Segoe Fluent Icons", "Segoe Fluent Icons not preferred");
        Require(AppIcons.ResolveFontFamilyForTest(p => p.EndsWith("segmdl2.ttf", StringComparison.OrdinalIgnoreCase))
            == "Segoe MDL2 Assets", "Segoe MDL2 fallback not selected");
        Require(AppIcons.ResolveFontFamilyForTest(_ => false) == "Segoe Fluent Icons",
            "icon font fallback default mismatch");
        foreach (double size in new[] { AppIcons.SizeSmall, AppIcons.SizeStandard, AppIcons.SizeAction, AppIcons.SizeHeading })
        {
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
            {
                double box = AppIcons.BoxFor(size, scale);
                Require(box >= size + 5, $"icon box too small for {size} at {scale}");
                Require(Math.Abs((box * scale) - Math.Round(box * scale)) < 0.02,
                    $"icon box not DPI-crisp at {scale} for {size}");
                Require(box == AppIcons.BoxFor(size, scale), "icon box metric not deterministic");
            }
        }
        Require(Enum.GetValues<AppGlyph>().Length >= 20, "icon palette incomplete");
        result["font"] = AppIcons.IconFontFamilyName;
        result["passed"] = true;
        result["detail"] = $"viewer {rows.Count} metadata fields/200% zoom/3-column reflow; "
            + $"{Enum.GetValues<AppGlyph>().Length} icons with {AppIcons.IconFontFamilyName} and crisp DPI boxes";
    }

    static void ProgressModel(Dictionary<string, object> result)
    {
        var t = new ProgressTracker();
        t.BeginRun(3);
        t.StartEntry(0, 3, true, "one.zip");
        Require(t.EntryIndeterminate && t.QueueIndeterminate, "preparing must be indeterminate");
        var fractions = new List<double> { t.EntryFraction };
        void Step(string stage, bool indet, double? fraction = null)
        {
            t.BeginStage(stage, indet, fraction ?? 0);
            if (fraction.HasValue && !indet) t.SetStageFraction(fraction.Value);
            double current = t.EntryFraction;
            Require(current + 0.0001 >= fractions[^1],
                $"progress regressed at {stage}: {current} < {fractions[^1]}");
            fractions.Add(current);
        }
        Step(ProgressTracker.Extracting, false, 0.5);
        Step(ProgressTracker.Extracting, false, 1.0);
        Step(ProgressTracker.Converting, false, 0.0);
        Step(ProgressTracker.Converting, false, 0.5);
        Step(ProgressTracker.Converting, false, 1.0);
        Step(ProgressTracker.Verifying, false, 0.5);
        Step(ProgressTracker.Verifying, false, 1.0);
        Step(ProgressTracker.Promoting, false, 0.0);
        Step(ProgressTracker.Promoting, false, 1.0);
        t.BeginStage(ProgressTracker.Cleanup, true);
        Require(t.EntryIndeterminate, "cleanup must be indeterminate");
        Require(t.EntryFraction >= 0.99 && t.QueuePercent < 34.0,
            $"cleanup must not complete entry before entry-end: {t.EntryFraction}");
        t.CompleteEntry("success", 1, 0, 0);
        Require(Math.Abs(t.QueuePercent - 33.3333) < 0.05, "first finished entry queue percentage mismatch");
        Require(t.Remaining == 2 && !t.Completed, "queue completion/remaining mismatch after first entry");

        t.StartEntry(1, 3, false, "two.iso");
        t.BeginStage(ProgressTracker.Converting, false, 0.5);
        double integrated = t.QueuePercent;
        Require(integrated > 33.4 && integrated < 66.6, "current entry progress not integrated into queue: " + integrated);
        Require(Math.Abs(t.EntryPercent - (0.04 + 0.78 * 0.5) * 100.0) < 0.01,
            "no-extraction conversion weight mismatch: " + t.EntryPercent);
        t.CompleteEntry("existing", 1, 1, 0);
        Require(Math.Abs(t.QueuePercent - 66.6667) < 0.05, "existing entry not counted in queue progress");
        t.StartEntry(2, 3, false, "three.iso");
        t.BeginStage(ProgressTracker.Converting, false, 1.0);
        t.BeginStage(ProgressTracker.Verifying, false, 1.0);
        t.BeginStage(ProgressTracker.Promoting, false, 1.0);
        t.CompleteEntry("failed", 1, 1, 1);
        Require(t.Completed && Math.Abs(t.QueuePercent - 100.0) < 0.001,
            "failed entry completion did not finalize queue");
        Require(t.Success == 1 && t.Existing == 1 && t.Failed == 1 && t.Remaining == 0,
            "result counts mismatch"); 

        t.BeginRun(1);
        t.StartEntry(0, 1, false, "cancel.iso");
        t.BeginStage(ProgressTracker.Converting, false, 0.5);
        double beforeCancel = t.QueuePercent;
        t.CompleteEntry("cancelled", 0, 0, 0);
        Require(t.QueuePercent > 0 && t.QueuePercent < 99.9 && !t.Completed && t.Cancelled == 1,
            $"cancelled entry must keep partial non-complete progress: {t.QueuePercent}");
        Require(Math.Abs(t.QueuePercent - beforeCancel) < 0.01, "cancelled cleanup changed partial progress");

        t.BeginRun(1);
        t.StartEntry(0, 1, false, "speed.iso");
        t.BeginStage(ProgressTracker.Converting, false, 0.5);
        var elapsed = TimeSpan.FromSeconds(2);
        long processed = 64L * 1024 * 1024, totalBytes = 128L * 1024 * 1024;
        double? speed = ProgressTracker.EffectiveSpeedMiBps(processed, elapsed, t);
        double? eta = ProgressTracker.RemainingSeconds(processed, totalBytes, speed, t);
        Require(speed.HasValue && speed.Value > 0 && eta.HasValue && eta.Value > 0,
            "measurable conversion speed/ETA not calculated");
        t.MarkPauseRequested();
        Require(!t.CanEstimate && !ProgressTracker.EffectiveSpeedMiBps(processed, elapsed, t).HasValue
            && !ProgressTracker.RemainingSeconds(processed, totalBytes, speed, t).HasValue,
            "pause did not clear speed/ETA");
        t.BeginRun(1);
        t.StartEntry(0, 1, false, "cancel-speed.iso");
        t.BeginStage(ProgressTracker.Converting, false, 0.5);
        t.MarkCancelRequested();
        Require(!ProgressTracker.EffectiveSpeedMiBps(processed, elapsed, t).HasValue
            && !ProgressTracker.RemainingSeconds(processed, totalBytes, speed, t).HasValue,
            "cancel did not clear speed/ETA");
        t.BeginRun(1);
        t.StartEntry(0, 1, false, "cleanup-speed.iso");
        t.BeginStage(ProgressTracker.Cleanup, true);
        Require(!ProgressTracker.EffectiveSpeedMiBps(processed, elapsed, t).HasValue
            && !ProgressTracker.RemainingSeconds(processed, totalBytes, speed, t).HasValue,
            "cleanup did not clear speed/ETA");

        result["passed"] = true;
        result["detail"] = "complete-cycle monotonic weights, integrated queue, counts, indeterminate stages, "
            + "cancel partial progress and pause/cancel/cleanup speed+ETA clearing verified";
    }

    static EncoderSettings Settings(string input, string output, List<string> files)
    {
        var settings = new EncoderSettings
        {
            Input = input, Output = output, Online = false, Delete = false,
            QueueFiles = files, ThreadsAuto = true, ChdmanPreference = ChdmanSelector.PreferenceAuto
        };
        EncoderProfiles.ApplyPreset(settings, EncoderProfileKind.Ps1Performance);
        settings.Input = input;
        settings.Output = output;
        settings.Online = false;
        settings.Delete = false;
        settings.QueueFiles = files;
        return settings;
    }

    static ProgressEvent ParseEvent(string line)
    {
        if (!line.StartsWith("GUI_PROGRESS:", StringComparison.Ordinal)) return null;
        return JsonData.Read<ProgressEvent>(Encoding.UTF8.GetString(
            Convert.FromBase64String(line["GUI_PROGRESS:".Length..])));
    }

    static void ProgressEngine(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p18-progress-engine");
        var previousDelay = ArchiveReader.TestChunkDelayMs;
        ArchiveReader.TestChunkDelayMs = 0;
        try
        {
            string input = Path.Combine(dir, "normal");
            string output = Path.Combine(dir, "out-normal");
            Directory.CreateDirectory(input);
            Directory.CreateDirectory(output);
            string zip = CreateZipWithIso(Path.Combine(input, "SLUS-00001.zip"), "PS1", "SLUS-00001", 2 * 1024 * 1024);
            var events = new List<ProgressEvent>();
            var tracker = new ProgressTracker();
            var lines = new List<string>();
            var stagesSeen = new HashSet<string>();
            double lastPercent = -1;
            bool monotonic = true;
            int code = Engine.Run(Settings(input, output, new List<string> { zip }), line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                    var ev = ParseEvent(line);
                    if (ev == null) return;
                    events.Add(ev);
                    tracker.Apply(ev);
                    if (ev.Event == "stage")
                    {
                        stagesSeen.Add(ev.Stage);
                        double p = tracker.EntryPercent;
                        if (p + 0.01 < lastPercent * 0.999) monotonic = false;
                        lastPercent = Math.Max(lastPercent, p);
                    }
                }
            }).GetAwaiter().GetResult();
            Require(code == 0, "normal progress conversion failed rc=" + code);
            Require(events.Any(e => e.Event == "start") && events.Any(e => e.Event == "entry-end" && e.Outcome == "success"),
                "normal conversion missing start/entry-end success events");
            foreach (string stage in new[]
            {
                ProgressTracker.Preparing, ProgressTracker.Extracting, ProgressTracker.Converting,
                ProgressTracker.Verifying, ProgressTracker.Promoting, ProgressTracker.Cleanup
            })
                Require(stagesSeen.Contains(stage), "normal conversion missing stage event: " + stage);
            Require(monotonic, "engine current-file progress regressed between stages");
            Require(tracker.Completed && Math.Abs(tracker.QueuePercent - 100.0) < 0.001
                && tracker.Success == 1 && tracker.Remaining == 0,
                $"normal conversion final progress mismatch queue={tracker.QueuePercent} success={tracker.Success}");
            Require(lines.Any(l => l.StartsWith("Etapa:", StringComparison.Ordinal)),
                "legacy Etapa report lines missing for compatibility");
            Require(Directory.GetFiles(output, "*.chd").Length == 1, "normal conversion CHD missing");

            // Pause during first entry of a two-entry queue: entry one finishes, entry two remains.
            string pauseInput = Path.Combine(dir, "pause");
            string pauseOut = Path.Combine(dir, "out-pause");
            Directory.CreateDirectory(pauseInput);
            Directory.CreateDirectory(pauseOut);
            string z1 = CreateZipWithIso(Path.Combine(pauseInput, "SLUS-00001.zip"), "PS1", "SLUS-00001", 1024 * 1024);
            string z2 = CreateZipWithIso(Path.Combine(pauseInput, "SLUS-00002.zip"), "PS1", "SLUS-00002", 1024 * 1024);
            var pauseTracker = new ProgressTracker();
            bool pauseRequested = false;
            ArchiveReader.TestChunkDelayMs = 6;
            Engine.PrepareRun();
            int pauseCode;
            try
            {
                pauseCode = Engine.Run(Settings(pauseInput, pauseOut, new List<string> { z1, z2 }), line =>
                {
                    var ev = ParseEvent(line);
                    if (ev == null) return;
                    lock (pauseTracker)
                    {
                        pauseTracker.Apply(ev);
                        if (!pauseRequested && ev.Event == "stage" && ev.Stage == ProgressTracker.Extracting
                            && ev.HasFraction && ev.Fraction > 0.05)
                        {
                            pauseRequested = true;
                            Engine.RequestPause();
                        }
                    }
                }).GetAwaiter().GetResult();
            }
            finally { Engine.FinishPreparedRun(); }
            Require(pauseCode == 2 && pauseRequested, "pause after current did not return 2: rc=" + pauseCode);
            Require(pauseTracker.Finished == 1 && pauseTracker.TotalEntries == 2 && pauseTracker.Remaining == 1
                && pauseTracker.EntryActive == false,
                $"paused queue counts mismatch finished={pauseTracker.Finished} remaining={pauseTracker.Remaining}");
            Require(Math.Abs(pauseTracker.QueuePercent - 50.0) < 0.3,
                "paused queue progress should reflect one finalized entry of two: " + pauseTracker.QueuePercent);

            // Cancel during extraction: cleanup must be recorded, outcome cancelled and progress not 100%.
            ArchiveReader.TestChunkDelayMs = 15;
            string cancelInput = Path.Combine(dir, "cancel");
            string cancelOut = Path.Combine(dir, "out-cancel");
            Directory.CreateDirectory(cancelInput);
            Directory.CreateDirectory(cancelOut);
            string cz = CreateZipWithIso(Path.Combine(cancelInput, "SLUS-00003.zip"), "PS1", "SLUS-00003", 2 * 1024 * 1024);
            var cancelTracker = new ProgressTracker();
            bool cancelRequested = false;
            var cancelStages = new HashSet<string>();
            int cancelCode = Engine.Run(Settings(cancelInput, cancelOut, new List<string> { cz }), line =>
            {
                var ev = ParseEvent(line);
                if (ev == null) return;
                lock (cancelTracker)
                {
                    cancelTracker.Apply(ev);
                    if (ev.Event == "stage") cancelStages.Add(ev.Stage);
                    if (!cancelRequested && ev.Event == "stage" && ev.Stage == ProgressTracker.Extracting
                        && ev.HasFraction && ev.Fraction > 0.05)
                    {
                        cancelRequested = true;
                        cancelTracker.MarkCancelRequested();
                        Engine.CancelNow();
                    }
                }
            }).GetAwaiter().GetResult();
            Require(cancelCode == 2 && cancelRequested, "cancel progress run did not return 2: rc=" + cancelCode);
            Require(cancelStages.Contains(ProgressTracker.Cleanup), "cancelled run did not report cleanup stage");
            Require(cancelTracker.Cancelled == 1 && cancelTracker.CurrentOutcome == "cancelled"
                && cancelTracker.QueuePercent > 0 && cancelTracker.QueuePercent < 99.9 && !cancelTracker.Completed,
                $"cancelled progress state mismatch outcome={cancelTracker.CurrentOutcome} "
                + $"queue={cancelTracker.QueuePercent}");
            Require(Directory.GetFiles(cancelOut, "*.chd").Length == 0, "cancelled run left a CHD");
            Require(Directory.GetDirectories(cancelInput, "native-*", SearchOption.AllDirectories).Length == 0,
                "cancelled run left temporary work directories");

            result["normalStages"] = stagesSeen.OrderBy(s => s).ToList();
            result["passed"] = true;
            result["detail"] = "engine progress stages=" + string.Join(",", stagesSeen.OrderBy(s => s))
                + $"; monotonic; pause rc=2 finished=1/2; cancel rc=2 partial={cancelTracker.QueuePercent:0.0}% "
                + "with cleanup";
        }
        finally
        {
            ArchiveReader.TestChunkDelayMs = previousDelay;
        }
    }

    static void LogFlow(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p18-log");
        var log = new ActivityLog(dir);
        try
        {
            var cases = new (string Text, LogSeverity Severity, string Stage)[]
            {
                ("Analyzing: SLUS-00001.iso", LogSeverity.Step, "analysis"),
                ("Extracting: SLUS-00001.iso", LogSeverity.Step, "extraction"),
                ("Compressing: Testing", LogSeverity.Step, "conversion"),
                ("Verifying: Testing", LogSeverity.Step, "verification"),
                ("Loading cover: SLUS-00001", LogSeverity.Step, "cover"),
                ("Cancelando: limpando temporários da entrada...", LogSeverity.Warning, "cleanup")
            };
            foreach (var item in cases)
            {
                var entry = log.Add(item.Text, item.Severity, "ctx");
                Require(entry != null && entry.Stage == item.Stage,
                    $"log stage inference mismatch for '{item.Text}': {entry?.Stage}");
                Require(ActivityLog.StageTag(entry.Stage) == item.Stage.ToUpperInvariant(),
                    "English stage tag mismatch: " + ActivityLog.StageTag(entry.Stage));
                string line = ActivityLog.FormatLine(entry);
                Require(line.Contains("[" + item.Stage.ToUpperInvariant() + "]"),
                    "file log line missing stage tag: " + line);
            }
            Localization.SetLanguage("pt-BR");
            try
            {
                Require(ActivityLog.StageTag("analysis") == "ANÁLISE"
                    && ActivityLog.StageTag("extraction") == "EXTRAÇÃO"
                    && ActivityLog.StageTag("conversion") == "CONVERSÃO"
                    && ActivityLog.StageTag("verification") == "VERIFICAÇÃO"
                    && ActivityLog.StageTag("cover") == "CAPA"
                    && ActivityLog.StageTag("cleanup") == "LIMPEZA",
                    "Portuguese stage tags mismatch");
                var pt = log.Add("Analisando: disco", LogSeverity.Step);
                Require(pt.Stage == "analysis" && pt.Text.StartsWith("Analisando"), "PT log entry mismatch");
            }
            finally { Localization.SetLanguage("en"); }
            log.Add("ERROR: synthetic failure", LogSeverity.Error);
            log.Add("Warning: synthetic warning", LogSeverity.Warning);
            log.Add("Saved: done", LogSeverity.Success);
            log.Add("duplicate-flow", LogSeverity.Info);
            log.Add("duplicate-flow", LogSeverity.Info);
            Require(log.SuppressedDuplicates >= 1, "duplicate suppression not counted");
            Require(log.Snapshot("Errors").All(e => e.Severity == LogSeverity.Error)
                && log.Snapshot("Warnings").All(e => e.Severity is LogSeverity.Warning or LogSeverity.Error)
                && log.Snapshot("Steps").All(e => e.Severity != LogSeverity.Info),
                "log filters mismatch");
            string export = Path.Combine(dir, "export.txt");
            Require(log.ExportTo(export) && File.Exists(export), "log export failed");
            string exported = File.ReadAllText(export);
            Require(exported.Contains("[ERROR]") && exported.Contains("[ANALYSIS]") && exported.Contains("duplicate-flow"),
                "exported log missing severity/stage tokens");
            Require(log.Flush(3000) && log.ReadAllText().Contains("[EXTRACTION]"),
                "complete file log missing stage tokens");
            result["passed"] = true;
            result["detail"] = "EN/PT stage inference/tags for analysis, extraction, conversion, verification, "
                + "cover and cleanup; colours tokens, filters, duplicate suppression, copy/export and file log verified";
        }
        finally { log.Close(); }
    }

    static void VersionChangelog(Dictionary<string, object> result)
    {
        var assembly = typeof(AppInfo).Assembly;
        var version = assembly.GetName().Version;
        Require(version != null && version.Major == 2 && version.Minor == 8 && version.Build == 0, "AssemblyVersion not 2.8.0.0");
        var file = FileVersionInfo.GetVersionInfo(assembly.Location);
        Require(file.FileVersion == "2.8.0.0", "FileVersion mismatch: " + file.FileVersion);
        Require(file.ProductVersion == "2.8.0", "ProductVersion mismatch: " + file.ProductVersion);
        Require(file.ProductName == "DiscForge CHD", "ProductName mismatch: " + file.ProductName);
        bool devStage = AppInfo.Stage == "DEV";
        string expectedVersion = devStage ? "2.8.0 DEV" : "2.8.0";
        Require(AppInfo.Version == "2.8.0"
            && AppInfo.DisplayVersion == expectedVersion
            && AppInfo.DisplayName == "DiscForge CHD " + expectedVersion,
            $"AppInfo visible version mismatch: {AppInfo.DisplayName}");
        Require(AppInfo.UserAgent == "DiscForge-CHD/2.8.0", "UserAgent version mismatch");

        var changelog = JsonData.ReadResource<Dictionary<string, string[]>>("changelog.json");
        foreach (string language in new[] { "en", "pt-BR" })
        {
            var lines = changelog[language];
            Require(lines[0] == "DiscForge CHD 2.8.0 — 20/12/2026", language + ": title mismatch: " + lines[0]);
            int stableIndex = Array.FindIndex(lines, l => l.StartsWith("2.7.0 — 05/10/2026", StringComparison.Ordinal));
            Require(stableIndex > 0, language + ": stable 2.7.0 history missing");
            var current = lines[..stableIndex];
            var bullets = current.Where(l => l.StartsWith("• ", StringComparison.Ordinal)).ToList();
            Require(bullets.Count == 10, language + ": expected 10 topics, got " + bullets.Count);
            Require(!lines.Any(l => l.StartsWith("2.7.0 DEV", StringComparison.Ordinal)),
                language + ": provisional 2.7.0 DEV entry still present");
            Require(current.All(l => !Regex.IsMatch(l, @"\bP\d\.\d|\b\d+/\d+ tests?\b|phase|fase",
                RegexOptions.IgnoreCase)), language + ": internal phase/test detail leaked into changelog");
        }
        string visibleTitle = "DiscForge CHD " + expectedVersion + " — 20/12/2026";
        Require(AppChangelog.Text.StartsWith(visibleTitle, StringComparison.Ordinal)
            && AppChangelog.PortugueseText.StartsWith(visibleTitle, StringComparison.Ordinal),
            "effective changelog title mismatch: " + visibleTitle);
        result["passed"] = true;
        result["version"] = AppInfo.Version;
        result["stage"] = AppInfo.Stage;
        result["displayVersion"] = AppInfo.DisplayVersion;
        result["assemblyVersion"] = assembly.GetName().Version?.ToString() ?? "";
        result["fileVersion"] = file.FileVersion;
        result["productVersion"] = file.ProductVersion;
        result["changelogTitle"] = visibleTitle;
        result["detail"] = "centralized version 2.8.0 (AssemblyVersion/FileVersion 2.8.0.0, ProductVersion 2.8.0), "
            + $"visible {AppInfo.DisplayVersion}, changelog DiscForge CHD 2.8.0 with 10 EN/PT topics and stable history intact";
    }
}
