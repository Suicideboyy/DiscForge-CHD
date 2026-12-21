using System.IO.Compression;
using System.Text.Json;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.UI;

/// <summary>P1.8 isolated-desktop UI evidence: 200% details window with
/// multi-column metadata, consistent icons, log colours/auto-scroll/stages,
/// complete-cycle progress during real conversion, pause and cancellation,
/// plus the 2.8.0 DEV changelog.</summary>
sealed partial class MainWindow
{
    static void P18WriteReport(string path, Dictionary<string, object> report)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, JsonSerializer.Serialize(report,
                new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    static bool VisualTreeContainsIcon(DependencyObject root)
    {
        if (root == null) return false;
        if (root is FontIcon icon && string.Equals(icon.Tag as string, "DiscForgeIcon", StringComparison.Ordinal))
            return true;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            if (VisualTreeContainsIcon(VisualTreeHelper.GetChild(root, i))) return true;
        return false;
    }

    static void P18CollectIcons(DependencyObject node, List<FontIcon> appIcons, ref int symbolIcons,
        ref int malformed)
    {
        if (node == null) return;
        if (node is SymbolIcon) symbolIcons++;
        if (node is FontIcon icon && string.Equals(icon.Tag as string, "DiscForgeIcon", StringComparison.Ordinal))
        {
            appIcons.Add(icon);
            bool square = Math.Abs(icon.Width - icon.Height) < 0.01;
            bool sized = icon.Width >= icon.FontSize + 5 && icon.Height >= icon.FontSize + 5;
            bool family = icon.FontFamily?.Source == AppIcons.IconFontFamilyName;
            bool aligned = icon.VerticalAlignment == VerticalAlignment.Center
                && (icon.HorizontalAlignment == HorizontalAlignment.Center
                    || icon.HorizontalAlignment == HorizontalAlignment.Left);
            if (!(square && sized && family && aligned && icon.Foreground != null && icon.UseLayoutRounding))
                malformed++;
        }
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
            P18CollectIcons(VisualTreeHelper.GetChild(node, i), appIcons, ref symbolIcons, ref malformed);
    }

    void P18CreateZipIso(string zipPath, string serial, int totalBytes)
    {
        string isoPath = zipPath + ".iso";
        if (File.Exists(isoPath)) File.Delete(isoPath);
        WriteSyntheticIso(isoPath, "PS1", serial);
        using (var stream = new FileStream(isoPath, FileMode.Append, FileAccess.Write, FileShare.None))
        {
            byte[] chunk = new byte[65536];
            long written = stream.Length;
            long size = Math.Max(written, totalBytes);
            while (written < size)
            {
                int count = (int)Math.Min(chunk.Length, size - written);
                for (int i = 0; i < count; i++) chunk[i] = (byte)(((written + i) * 37 + ((written + i) >> 8) * 11) & 0xFF);
                stream.Write(chunk, 0, count);
                written += count;
            }
        }
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using (var stream = File.Create(zipPath))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry(serial + ".iso", CompressionLevel.Fastest);
            using var output = entry.Open();
            using var input = File.OpenRead(isoPath);
            input.CopyTo(output);
        }
        try { File.Delete(isoPath); } catch (Exception) { }
    }

    async Task<bool> P18WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
            await Task.Delay(20);
        return condition();
    }

    async Task RunP18UiTestAsync(string reportPath, string screenshotDir)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        var watch = Stopwatch.StartNew();
        string shotDir = string.IsNullOrWhiteSpace(screenshotDir) ? "" : Path.GetFullPath(screenshotDir);
        async Task Snap(string name)
        {
            if (shotDir.Length == 0) return;
            Directory.CreateDirectory(shotDir);
            await SaveSnapshotAsync(Path.Combine(shotDir, name));
        }
        string screenshotFile = "";
        try
        {
            await Task.Delay(900);
            string workDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? ".", "p18-ui-work");
            if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
            Directory.CreateDirectory(workDir);

            // 1. Version / About / 2.8.0 DEV 10-topic changelog.
            ShowPage(2);
            await Task.Delay(150);
            aboutChanges.IsExpanded = true;
            await Task.Delay(200);
            string fullChangelog = AppIcons.ContentText(aboutChanges.Content);
            int stableAt = fullChangelog.IndexOf("2.7.0 — 05/10/2026", StringComparison.Ordinal);
            string devChangelog = stableAt > 0 ? fullChangelog[..stableAt] : fullChangelog;
            int topics = devChangelog.Split('\n')
                .Count(l => l.TrimStart().StartsWith("• ", StringComparison.Ordinal));
            bool versionUi = devChangelog.Contains("DiscForge CHD 2.8.0 DEV", StringComparison.Ordinal)
                && topics == 10 && VisualTreeContainsText(pages[2], "2.8.0 DEV")
                && !devChangelog.Contains("2.7.0 DEV", StringComparison.Ordinal);
            await Snap("p18-changelog.png");
            ShowPage(0);
            await Task.Delay(150);

            // 2. Icon audit: all app icons are vector FontIcons from the centralized
            // system font with uniform square boxes and no malformed/cropped sizes.
            var appIcons = new List<FontIcon>();
            int symbolIcons = 0, malformedIcons = 0;
            P18CollectIcons(workspace, appIcons, ref symbolIcons, ref malformedIcons);
            bool iconsOk = symbolIcons == 0 && appIcons.Count >= 12 && malformedIcons == 0
                && !string.IsNullOrWhiteSpace(AppIcons.IconFontFamilyName)
                && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                    AppIcons.IconFontFamilyName == "Segoe Fluent Icons" ? "SegoeIcons.ttf" : "segmdl2.ttf"));
            double rasterScale = workspace.XamlRoot?.RasterizationScale ?? 1.0;
            bool navIcons = VisualTreeContainsIcon(navConversion) && VisualTreeContainsIcon(navSettings)
                && VisualTreeContainsIcon(navAbout)
                && AppIcons.ButtonText(navConversion) == Localization.T("Conversion");
            bool actionIcons = VisualTreeContainsIcon(start) && VisualTreeContainsIcon(stop)
                && VisualTreeContainsIcon(stopNow) && VisualTreeContainsIcon(openOutput);
            await Snap("p18-icons.png");

            // 3. Enlarged cover details window: 200% default zoom, aspect preserved,
            // scrollable image, prominent title, multi-column metadata grid, ESC close,
            // no Fit control and no new online lookups.
            int pngW = 900, pngH = 700;
            byte[] png = BuildTestPng(pngW, pngH);
            var viewerInfo = new GameInfo
            {
                Title = "P18 Details Title", Serial = "SLUS-00001", OriginalSerial = "SLUS-00001",
                System = "PS1", Type = "CD", Region = "NTSC-U", VolumeLabel = "P18VOL",
                Year = "1998", ReleaseDate = "1998-05-01", Developer = "Studio P18",
                Publisher = "Publisher P18", Languages = "English, Portuguese", Genre = "Action",
                Revision = "1.0", DiscNumber = "1", MetadataProvider = "PSX Data Center",
                MetadataConfidence = "exact", CoverProvider = "xlenore/psx-covers",
                Status = "READY", CurrentFormat = "CHD v5", SourceFormat = "ISO",
                SourceSize = 1048576, CurrentSize = 524288,
                Source = "PRIVATE_SOURCE_SHOULD_NOT_APPEAR", CoverUrl = "https://private.invalid/cover"
            };
            var beforeLookupLogs = activityLog.Snapshot("All").Count(e =>
                e.Text.StartsWith("Consulting metadata", StringComparison.OrdinalIgnoreCase)
                || e.Text.StartsWith("Loading cover", StringComparison.OrdinalIgnoreCase));
            game.SetCoverForTest(png, viewerInfo);
            await Task.Delay(120);
            game.ActivateCoverForTest();
            await P18WaitUntil(() => coverViewer != null, 3000);
            await Task.Delay(450);
            var viewer = coverViewer;
            bool detailsOpened = viewer != null && !viewer.ClosedForTest;
            bool detailsOwner = viewer != null
                && viewer.OwnerHandleForTest == WinRT.Interop.WindowNative.GetWindowHandle(this);
            bool detailsTitle = viewer != null && viewer.TitleTextForTest.Contains("P18 Details Title");
            bool detailsZoom = viewer != null && Math.Abs(viewer.ZoomForTest - 2.0) < 0.001
                && viewer.ZoomTextForTest.StartsWith("200%", StringComparison.Ordinal)
                && Math.Abs(viewer.ImageWidthForTest - pngW * 2) < 0.1
                && Math.Abs(viewer.ImageHeightForTest - pngH * 2) < 0.1
                && viewer.ImagePixelWidthForTest == pngW;
            bool detailsGrid = viewer != null && viewer.MetadataColumnCountForTest >= 2
                && viewer.MetadataCellCountForTest >= 20
                && viewer.MetadataRowCountForTest >= 21;
            bool detailsScroll = viewer != null && viewer.ImageScrollableForTest
                && (viewer.ScrollableWidthForTest > 0 || viewer.ScrollableHeightForTest > 0);
            bool detailsFitRemoved = viewer != null && viewer.FitControlRemovedForTest;
            bool detailsEscape = viewer != null && viewer.EscapeWiredForTest
                && viewer.EscapeAcceleratorCountForTest == 1;
            var afterLookupLogs = activityLog.Snapshot("All").Count(e =>
                e.Text.StartsWith("Consulting metadata", StringComparison.OrdinalIgnoreCase)
                || e.Text.StartsWith("Loading cover", StringComparison.OrdinalIgnoreCase));
            bool detailsNoDownload = beforeLookupLogs == afterLookupLogs;
            if (viewer != null && shotDir.Length > 0)
            {
                Directory.CreateDirectory(shotDir);
                screenshotFile = Path.Combine(shotDir, "p18-details-window.png");
                await viewer.SaveSnapshotAsync(screenshotFile);
            }
            bool detailsScreenshot = screenshotFile.Length > 0 && File.Exists(screenshotFile)
                && new FileInfo(screenshotFile).Length > 5000;
            bool detailsNarrowColumns = false;
            if (viewer != null)
            {
                viewer.ResizeForTest(820, 620);
                await Task.Delay(200);
                detailsNarrowColumns = viewer.MetadataColumnCountForTest is >= 1 and <= 3;
                viewer.ResizeForTest(1320, 820);
                await Task.Delay(150);
                detailsGrid &= viewer.MetadataColumnCountForTest >= 2;
                viewer.InvokeEscapeForTest();
                await Task.Delay(250);
            }
            bool detailsClosed = coverViewer == null && (viewer == null || viewer.ClosedForTest);

            // 4. Log: severity colours, stage tags, filters, dynamic updates and
            // persisted auto-scroll respecting reading position.
            activityLog.Add("P18 info sample", LogSeverity.Info, "ctx");
            activityLog.Add("Analyzing: P18 sample", LogSeverity.Step, "ctx");
            activityLog.Add("Extracting: P18 sample", LogSeverity.Step, "ctx");
            activityLog.Add("Compressing: P18 sample", LogSeverity.Step, "ctx");
            activityLog.Add("Verifying: P18 sample", LogSeverity.Step, "ctx");
            activityLog.Add("Loading cover: P18 sample", LogSeverity.Step, "ctx");
            activityLog.Add("Cancelando: limpando temporários da entrada...", LogSeverity.Warning, "ctx");
            activityLog.Add("Cover saved: P18 sample", LogSeverity.Success, "ctx");
            activityLog.Add("P18 dynamic ok line", LogSeverity.Success, "ctx");
            activityLog.Add("P18 warning line", LogSeverity.Warning, "ctx");
            activityLog.Add("P18 error line", LogSeverity.Error, "ctx");
            await Task.Delay(350);
            logPanel.Refresh(true);
            string visible = logPanel.ReadVisibleText();
            var severityColors = new[] { LogSeverity.Info, LogSeverity.Step, LogSeverity.Success,
                LogSeverity.Warning, LogSeverity.Error }
                .Select(ActivityLogPanel.SeverityColorForTest).ToArray();
            Color infoC = severityColors[0], stepC = severityColors[1], okC = severityColors[2],
                warnC = severityColors[3], errC = severityColors[4];
            bool logColors = severityColors.Distinct().Count() == 5
                && infoC.R > 200 && infoC.G > 200 && infoC.B > 200
                && stepC.B > stepC.G && stepC.B > 100
                && okC.G > okC.R && okC.G > okC.B
                && warnC.R > 200 && warnC.G > 140 && warnC.B < 130
                && errC.R > errC.G && errC.R > errC.B;
            bool logTokens = visible.Contains("[INFO]") && visible.Contains("[STEP]")
                && visible.Contains("[OK]") && visible.Contains("[WARN]") && visible.Contains("[ERROR]")
                && visible.Contains("[ANALYSIS]") && visible.Contains("[EXTRACTION]")
                && visible.Contains("[CONVERSION]") && visible.Contains("[VERIFICATION]")
                && visible.Contains("[COVER]") && visible.Contains("[CLEANUP]");
            logPanel.FilterControl.SelectedItem = "Errors";
            await Task.Delay(250);
            logPanel.Refresh(true);
            string filteredErrors = logPanel.ReadVisibleText();
            bool logFilterErrors = filteredErrors.Contains("P18 error line")
                && !filteredErrors.Contains("P18 info sample")
                && logPanel.VisibleCount <= 20;
            logPanel.FilterControl.SelectedItem = "Warnings";
            await Task.Delay(250);
            logPanel.Refresh(true);
            string filteredWarn = logPanel.ReadVisibleText();
            bool logFilterWarn = filteredWarn.Contains("P18 warning line")
                && filteredWarn.Contains("P18 error line") && !filteredWarn.Contains("P18 info sample");
            logPanel.FilterControl.SelectedItem = "All";
            await Task.Delay(250);
            logPanel.Refresh(true);

            for (int i = 0; i < 90; i++)
                activityLog.Add("P18 scroll filler " + i.ToString("D2"), LogSeverity.Info, "scroll");
            await Task.Delay(400);
            logPanel.Refresh(true);
            bool scrollableLog = logPanel.ScrollableHeightForTest > 40;
            logPanel.AutoScrollControl.IsChecked = false;
            await Task.Delay(200);
            var prefsOff = AppPreferences.LoadOrNew(PreferencesPath, out _, out _, out _);
            bool autoScrollOffPersisted = prefsOff.LogAutoScroll is false;
            logPanel.LogScroller.ChangeView(null, 0, null, true);
            await Task.Delay(150);
            double offsetBefore = logPanel.VerticalOffsetForTest;
            activityLog.Add("P18 while auto-scroll off", LogSeverity.Info, "scroll");
            logPanel.Invalidate();
            await Task.Delay(350);
            bool logKeptReading = logPanel.ReadVisibleText().Contains("P18 while auto-scroll off")
                && Math.Abs(logPanel.VerticalOffsetForTest - offsetBefore) <= 4.0
                && !logPanel.IsAtBottomForTest;
            logPanel.AutoScrollControl.IsChecked = true;
            await Task.Delay(350);
            var prefsOn = AppPreferences.LoadOrNew(PreferencesPath, out _, out _, out _);
            bool autoScrollOnPersisted = prefsOn.LogAutoScroll is true;
            bool autoScrollLatest = logPanel.IsAtBottomForTest
                && logPanel.ReadVisibleText().Contains("P18 while auto-scroll off");
            int visibleBeforeDynamic = logPanel.VisibleCount;
            activityLog.Add("P18 dynamic event message", LogSeverity.Info, "dyn");
            await Task.Delay(350);
            bool logDynamic = logPanel.ReadVisibleText().Contains("P18 dynamic event message")
                && logPanel.VisibleCount >= visibleBeforeDynamic;
            await Snap("p18-log.png");

            // 5. Real conversion with complete-cycle progress, extraction delay,
            // pause clearing stale speed/ETA, cancellation cleanup and completion.
            string inputDir = Path.Combine(workDir, "input");
            string zipPath = Path.Combine(inputDir, "SLUS-00001.zip");
            Directory.CreateDirectory(inputDir);
            P18CreateZipIso(zipPath, "SLUS-00001", 8 * 1024 * 1024);
            async Task PrepareRun(string outputDir)
            {
                Directory.CreateDirectory(outputDir);
                loadingPreferences = true;
                try
                {
                    suppressInputEvents = true;
                    SetInputTextProgrammatic(inputDir);
                    output.Text = outputDir;
                    defaultOutput = outputDir;
                    online.IsChecked = false;
                    autoIdentify.IsChecked = false;
                    loadCovers.IsChecked = false;
                    delete.IsChecked = false;
                    saveCover.IsChecked = false;
                    selectedProfile = EncoderProfileKind.Ps1Performance;
                    profileUserChosen = true;
                    ApplyPresetToControls(EncoderProfileKind.Ps1Performance);
                }
                finally
                {
                    suppressInputEvents = false;
                    loadingPreferences = false;
                }
                UpdateOnlineOptionAvailability(!running);
                UpdateProfileUi();
                UpdateCompatibility();
                UpdateStartEnabled();
                if (queueItems.Count == 0) await AnalyzeQueueAsync();
                UpdateProfileUi();
                UpdateCompatibility();
                UpdateStartEnabled();
            }

            string out1 = Path.Combine(workDir, "out1");
            await PrepareRun(out1);
            ArchiveReader.TestChunkDelayMs = 8;
            var run1 = StartAsync();
            var stagesSeen = new HashSet<string>();
            var samples = new List<Dictionary<string, object>>();
            bool monotonicProgress = true;
            double lastStageValue = -1;
            bool capturedDuring = false;
            var runWatch = Stopwatch.StartNew();
            while (!run1.IsCompleted && runWatch.ElapsedMilliseconds < 60000)
            {
                await Task.Delay(25);
                if (!running || !progress.EntryActive) continue;
                if (progress.Stage.Length > 0) stagesSeen.Add(progress.Stage);
                double v = stage.Value;
                if (v + 0.2 < lastStageValue) monotonicProgress = false;
                lastStageValue = Math.Max(lastStageValue, v);
                if (samples.Count < 12)
                {
                    samples.Add(new Dictionary<string, object>
                    {
                        ["stage"] = progress.Stage, ["entryPercent"] = stage.Value,
                        ["queuePercent"] = batch.Value, ["speed"] = speedText.Text,
                        ["eta"] = etaText.Text, ["elapsed"] = elapsed.Text,
                        ["stageLabel"] = currentStep.Text, ["counts"] = progressCounts.Text
                    });
                }
                if (!capturedDuring && v > 1.0 && stagePercent.Text != "0%" && shotDir.Length > 0)
                {
                    capturedDuring = true;
                    Directory.CreateDirectory(shotDir);
                    await SaveSnapshotAsync(Path.Combine(shotDir, "p18-progress-conversion.png"));
                    report["progressCapture"] = new Dictionary<string, object>
                    {
                        ["stage"] = progress.Stage, ["entryPercent"] = stage.Value,
                        ["queuePercent"] = batch.Value, ["speed"] = speedText.Text,
                        ["eta"] = etaText.Text, ["status"] = status.Text
                    };
                }
            }
            if (!run1.IsCompleted)
            {
                RequestStopNow();
                await Task.WhenAny(run1, Task.Delay(10000));
                throw new TimeoutException("P18 conversion did not complete in 60 s.");
            }
            await run1;
            ArchiveReader.TestChunkDelayMs = 0;
            await Task.Delay(150);
            bool conversionDone = status.Text == Localization.T("Conversion complete")
                && progress.Completed && progress.Success == 1 && progress.Remaining == 0;
            bool progressBarsDone = Math.Abs(stage.Value - 100.0) < 0.2
                && Math.Abs(batch.Value - 100.0) < 0.2
                && stagePercent.Text == "100%" && batchStatus.Text.StartsWith("100%", StringComparison.Ordinal);
            bool progressDetails = currentStep.Text.Contains("1 / 1")
                && progressCounts.Text.Contains("1")
                && samples.Count >= 2;
            bool progressMonotonic = monotonicProgress && stagesSeen.Count >= 2
                && (stagesSeen.Contains(ProgressTracker.Extracting)
                    || stagesSeen.Contains(ProgressTracker.Converting));
            string tempDir = Path.Combine(inputDir, "temp");
            bool outputOk = Directory.GetFiles(out1, "*.chd").Length == 1
                && (!Directory.Exists(tempDir)
                    || Directory.GetDirectories(tempDir, "native-*").Length == 0);
            await Snap("p18-progress-complete.png");

            // Pause request clears speed/ETA and stops after the current entry.
            string out2 = Path.Combine(workDir, "out2");
            await PrepareRun(out2);
            ArchiveReader.TestChunkDelayMs = 12;
            var run2 = StartAsync();
            bool pauseActive = await P18WaitUntil(() => running && progress.EntryActive && stage.Value > 1.0, 15000);
            RequestStop();
            bool pauseCleared = speedText.Text == "— MiB/s" && etaText.Text == "—"
                && currentSpeedMiBps == null && currentEtaSeconds == null;
            bool pauseFinished = await P18WaitUntil(() => run2.IsCompleted, 30000);
            if (!pauseFinished) { RequestStopNow(); await Task.WhenAny(run2, Task.Delay(10000)); }
            await run2;
            ArchiveReader.TestChunkDelayMs = 0;
            bool pauseStatus = pauseFinished && status.Text == Localization.T("Stopped after the current input");
            bool pauseCompletedCurrent = Directory.GetFiles(out2, "*.chd").Length == 1
                && speedText.Text == "— MiB/s" && etaText.Text == "—";
            await Snap("p18-progress-paused.png");

            // Stop now clears speed/ETA, keeps queue incomplete and logs cleanup.
            string out3 = Path.Combine(workDir, "out3");
            await PrepareRun(out3);
            ArchiveReader.TestChunkDelayMs = 15;
            var run3 = StartAsync();
            bool cancelActive = await P18WaitUntil(() => running && progress.EntryActive && stage.Value > 1.0, 15000);
            RequestStopNow();
            bool cancelCleared = speedText.Text == "— MiB/s" && etaText.Text == "—"
                && currentSpeedMiBps == null && currentEtaSeconds == null;
            bool cancelFinished = await P18WaitUntil(() => run3.IsCompleted, 30000);
            if (!cancelFinished) await Task.WhenAny(run3, Task.Delay(10000));
            await run3;
            ArchiveReader.TestChunkDelayMs = 0;
            await RefreshTelemetry();
            var lastTelemetry = telemetry.HistorySnapshot().LastOrDefault();
            bool cancelStatus = cancelFinished
                && status.Text == Localization.T("Stopped now; temporary files removed");
            bool cancelProgress = Math.Abs(batch.Value - 100.0) > 0.1
                && progress.Cancelled == 1 && !progress.Completed;
            bool cancelTelemetry = currentSpeedMiBps == null && currentEtaSeconds == null
                && (lastTelemetry == null || !lastTelemetry.SpeedMiBps.HasValue
                    || lastTelemetry.SpeedMiBps.Value <= 0)
                && (lastTelemetry == null || !lastTelemetry.RemainingSeconds.HasValue);
            bool cancelCleanup = activityLog.Snapshot("All").Any(e => e.Stage == "cleanup"
                    && (e.Text.Contains("cleanup", StringComparison.OrdinalIgnoreCase)
                        || e.Text.Contains("limpeza", StringComparison.OrdinalIgnoreCase)))
                && activityLog.Snapshot("All").Any(e => e.Stage == "cleanup"
                    && (e.Text.Contains("Cancelando", StringComparison.OrdinalIgnoreCase)
                        || e.Text.Contains("Canceling", StringComparison.OrdinalIgnoreCase)))
                && Directory.GetFiles(out3, "*.chd").Length == 0;
            await Snap("p18-progress-cancelled.png");
            await Task.Delay(120);
            logPanel.Refresh(true);
            await Snap("p18-final.png");

            bool iconsFinal = false;
            {
                var finalIcons = new List<FontIcon>();
                int finalSymbols = 0, finalMalformed = 0;
                P18CollectIcons(workspace, finalIcons, ref finalSymbols, ref finalMalformed);
                iconsFinal = finalSymbols == 0 && finalMalformed == 0 && finalIcons.Count >= 12;
            }

            report["versionUi"] = versionUi;
            report["changelogTopics"] = topics;
            report["icons"] = new Dictionary<string, object>
            {
                ["appIcons"] = appIcons.Count, ["symbolIcons"] = symbolIcons,
                ["malformed"] = malformedIcons, ["font"] = AppIcons.IconFontFamilyName,
                ["rasterizationScale"] = rasterScale, ["nav"] = navIcons, ["actions"] = actionIcons,
                ["final"] = iconsFinal
            };
            report["details"] = new Dictionary<string, object>
            {
                ["opened"] = detailsOpened, ["owner"] = detailsOwner, ["title"] = detailsTitle,
                ["zoom200"] = detailsZoom, ["multiColumn"] = detailsGrid, ["scrollable"] = detailsScroll,
                ["fitRemoved"] = detailsFitRemoved, ["escape"] = detailsEscape,
                ["noDownload"] = detailsNoDownload, ["screenshot"] = detailsScreenshot,
                ["narrowColumns"] = detailsNarrowColumns, ["closed"] = detailsClosed
            };
            report["log"] = new Dictionary<string, object>
            {
                ["colors"] = logColors, ["tokens"] = logTokens, ["filterErrors"] = logFilterErrors,
                ["filterWarnings"] = logFilterWarn, ["scrollable"] = scrollableLog,
                ["autoScrollOffPersisted"] = autoScrollOffPersisted,
                ["keptReading"] = logKeptReading, ["autoScrollOnPersisted"] = autoScrollOnPersisted,
                ["autoScrollLatest"] = autoScrollLatest, ["dynamic"] = logDynamic
            };
            report["progress"] = new Dictionary<string, object>
            {
                ["monotonic"] = progressMonotonic, ["stages"] = stagesSeen.OrderBy(s => s).ToList(),
                ["samples"] = samples, ["done"] = conversionDone, ["barsDone"] = progressBarsDone,
                ["details"] = progressDetails, ["output"] = outputOk,
                ["capturedDuring"] = capturedDuring,
                ["pauseActive"] = pauseActive, ["pauseCleared"] = pauseCleared,
                ["pauseStatus"] = pauseStatus, ["pauseCompletedCurrent"] = pauseCompletedCurrent,
                ["cancelActive"] = cancelActive, ["cancelCleared"] = cancelCleared,
                ["cancelStatus"] = cancelStatus, ["cancelProgress"] = cancelProgress,
                ["cancelTelemetry"] = cancelTelemetry, ["cancelCleanup"] = cancelCleanup
            };
            report["timingMs"] = watch.ElapsedMilliseconds;
            report["passed"] = versionUi && topics == 10
                && symbolIcons == 0 && malformedIcons == 0 && appIcons.Count >= 12 && iconsOk
                && navIcons && actionIcons && iconsFinal
                && detailsOpened && detailsOwner && detailsTitle && detailsZoom && detailsGrid
                && detailsScroll && detailsFitRemoved && detailsEscape && detailsNoDownload
                && detailsScreenshot && detailsNarrowColumns && detailsClosed
                && logColors && logTokens && logFilterErrors && logFilterWarn && scrollableLog
                && autoScrollOffPersisted && logKeptReading && autoScrollOnPersisted
                && autoScrollLatest && logDynamic
                && progressMonotonic && conversionDone && progressBarsDone && progressDetails && outputOk
                && pauseActive && pauseCleared && pauseStatus && pauseCompletedCurrent
                && cancelActive && cancelCleared && cancelStatus && cancelProgress
                && cancelTelemetry && cancelCleanup;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            ArchiveReader.TestChunkDelayMs = 0;
            P18WriteReport(reportPath, report);
            Close();
        }
    }
}
