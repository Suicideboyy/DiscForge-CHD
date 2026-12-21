using System.Text.Json;

/// <summary>Non-intrusive isolated-desktop P1.4 tests: automatic queue restore,
/// Stop Now responsiveness/cleanup/restart and normal window close while running.</summary>
sealed partial class MainWindow
{
    static readonly JsonSerializerOptions P13Json = new() { WriteIndented = true };

    static void WriteP13Report(string path, Dictionary<string, object> report)
    {
        string full = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, JsonSerializer.Serialize(report, P13Json), new UTF8Encoding(false));
    }

    async Task RunStartupQueueTestAsync(string reportPath, string alternateFolder)
    {
        var watch = Stopwatch.StartNew();
        var report = new Dictionary<string, object> { ["passed"] = false };
        try
        {
            Task startup = startupQueueTask;
            if (!string.IsNullOrWhiteSpace(alternateFolder))
            {
                await Task.Delay(180);
                await SetInputFolderAsync(alternateFolder, true);
                if (startup != null)
                {
                    try { await startup.WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception) { }
                }
            }
            else if (startup != null)
            {
                await startup.WaitAsync(TimeSpan.FromSeconds(120));
            }
            for (int i = 0; i < 200 && analysisPending; i++)
                await Task.Delay(50);
            await Task.Delay(120);
            var persisted = AppPreferences.LoadOrNew(PreferencesPath, out bool exists, out _, out _);
            report["passed"] = true;
            report["startupFresh"] = startupFresh;
            report["startupAutoRestoreStarted"] = startupAutoRestoreStarted;
            report["queueCount"] = queueItems.Count;
            report["validCount"] = queueItems.Count(i => i.Valid);
            report["queueNames"] = queueItems.Take(8).Select(i => i.Name).ToList();
            report["input"] = input.Text.Trim();
            report["output"] = output.Text.Trim();
            report["running"] = running;
            report["pathNoticeOpen"] = pathNotice.IsOpen;
            report["explicitCount"] = explicitDisplayFiles.Count;
            report["preferencesExists"] = exists;
            report["preferencesInput"] = persisted.Input;
            report["preferencesOutput"] = persisted.Output;
            report["preferencesExplicitCount"] = persisted.ExplicitFiles?.Count ?? 0;
            report["selectedProfileId"] = SelectedProfileId();
            report["customProfileCount"] = customProfiles.Count;
            report["customProfileNames"] = customProfiles.Select(c => c.Name).ToList();
            report["saveCover"] = saveCover.IsChecked == true;
            report["chdmanPreference"] = SelectedChdmanPreference();
            report["threadsAuto"] = manualThreadsAuto.IsChecked == true;
            report["threads"] = double.IsFinite(threads.Value) ? (int)threads.Value : 0;
            report["extractionLimitMiB"] = SelectedExtractionLimitMiB();
            report["deleteChecked"] = delete.IsChecked == true;
            report["manualPanelVisible"] = manualPanel.Visibility == Visibility.Visible;
            report["compressionOptionsExpanded"] = compressionOptionsExpanded;
            report["profileSelectorCount"] = profileSelector.Items.Count;
            report["saveCoverEnabled"] = saveCover.IsEnabled;
            report["elapsedMs"] = watch.ElapsedMilliseconds;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            WriteP13Report(reportPath, report);
            Close();
        }
    }

    static List<string> P13NativeLeftovers(string input)
    {
        string temp = Path.Combine(input, "temp");
        if (!Directory.Exists(temp)) return new List<string>();
        return Directory.GetDirectories(temp)
            .Where(d => Path.GetFileName(d).StartsWith("native-", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileName).ToList();
    }

    static string P13Hash(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return "";
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    void WriteP13CloseReport()
    {
        if (string.IsNullOrWhiteSpace(p13CloseReportPath)) return;
        try
        {
            p13CloseWatch.Stop();
            var report = new Dictionary<string, object>
            {
                ["passed"] = !running && p13CloseWatch.ElapsedMilliseconds < 12000,
                ["mode"] = "close",
                ["closeMs"] = p13CloseWatch.ElapsedMilliseconds,
                ["running"] = running,
                ["closed"] = closed,
                ["sourceUnchanged"] = !string.IsNullOrWhiteSpace(p13CloseSource)
                    && P13Hash(p13CloseSource) == p13CloseSourceHash,
                ["leftovers"] = P13NativeLeftovers(p13CloseInput),
                ["outputChds"] = Directory.Exists(p13CloseOutput)
                    ? Directory.GetFiles(p13CloseOutput, "*.chd").Length : 0,
                ["pendingTemps"] = Directory.Exists(p13CloseOutput)
                    ? Directory.GetFiles(p13CloseOutput, ".chdopt-*.tmp").Length : 0
            };
            report["passed"] = (bool)report["passed"] && (bool)report["sourceUnchanged"]
                && ((List<string>)report["leftovers"]).Count == 0
                && (int)report["pendingTemps"] == 0;
            WriteP13Report(p13CloseReportPath, report);
        }
        catch (Exception ex)
        {
            try
            {
                WriteP13Report(p13CloseReportPath, new Dictionary<string, object>
                {
                    ["passed"] = false, ["mode"] = "close", ["error"] = ex.ToString()
                });
            }
            catch (Exception) { }
        }
    }

    bool P13ConversionActive()
    {
        var entries = activityLog.Snapshot("All");
        return entries.Any(e => e.Text.Contains("Extracting", StringComparison.OrdinalIgnoreCase)
            || e.Text.Contains("Descompactando", StringComparison.OrdinalIgnoreCase)
            || e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
            || e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
            || e.Text.Contains("Verifying", StringComparison.OrdinalIgnoreCase));
    }

    async Task<bool> P13WaitIdleAsync(Task runTask, int timeoutMs)
    {
        try { await runTask.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs)); } catch (Exception) { }
        for (int i = 0; i < 40 && running; i++) await Task.Delay(25);
        return !running;
    }

    async Task RunUiCancelTestAsync(string reportPath, string mode, string inputPath,
        string outputPath, string extra)
    {
        var report = new Dictionary<string, object> { ["passed"] = false, ["mode"] = mode };
        var watch = Stopwatch.StartNew();
        try
        {
            loadingPreferences = true;
            try
            {
                suppressInputEvents = true;
                input.Text = inputPath;
                output.Text = outputPath;
                defaultOutput = outputPath;
                autoIdentify.IsChecked = mode != "cancel";
                online.IsChecked = mode != "cancel";
                loadCovers.IsChecked = mode != "cancel";
                UpdateOnlineOptionAvailability(true);
                delete.IsChecked = false;
                saveCover.IsChecked = false;
                selectedProfile = EncoderProfileKind.Ps2Performance;
                profileUserChosen = true;
            }
            finally
            {
                suppressInputEvents = false;
                loadingPreferences = false;
            }
            Directory.CreateDirectory(inputPath);
            Directory.CreateDirectory(outputPath);
            string source = Directory.GetFiles(inputPath).OrderBy(p => p).FirstOrDefault() ?? "";
            string before = P13Hash(source);
            await AnalyzeQueueAsync();
            if (queueItems.Count == 0 || !queueItems.Any(i => i.Valid))
                throw new InvalidOperationException("P1.4 UI test fixture queue is empty/invalid.");
            UpdateProfileUi();
            UpdateCompatibility();
            UpdateStartEnabled();
            if (mode == "close")
            {
                p13CloseReportPath = reportPath;
                p13CloseInput = inputPath;
                p13CloseOutput = outputPath;
                p13CloseSource = source;
                p13CloseSourceHash = before;
                p13CloseWatch.Restart();
            }
            var runTask = StartAsync();
            bool active = false;
            for (int i = 0; i < 400 && !active; i++)
            {
                active = running && P13ConversionActive();
                if (!active) await Task.Delay(25);
            }
            if (!active) throw new InvalidOperationException("Conversion did not reach extraction/analysis state.");
            if (mode == "close")
            {
                report["closeInitiatedAtMs"] = watch.ElapsedMilliseconds;
                if (HandleClosingRequest()) return;
                Close();
                return;
            }
            if (mode == "metadata")
            {
                bool extractedBefore = !activityLog.Snapshot("All").Any(e =>
                    e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Done:", StringComparison.OrdinalIgnoreCase));
                long earlyDeadline = watch.ElapsedMilliseconds + 8000;
                while (watch.ElapsedMilliseconds < earlyDeadline
                    && !(game.CoverLoadedForTest && game.LookupTextForTest.Contains(Localization.T("Game identified"))))
                    await Task.Delay(25);
                bool extractionActive = !activityLog.Snapshot("All").Any(e =>
                    e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Done:", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(extra))
                    await SaveSnapshotAsync(extra);
                report["earlyEventDuringExtraction"] = extractedBefore;
                report["extractionStillActiveAtCapture"] = extractionActive;
                report["coverLoaded"] = game.CoverLoadedForTest;
                report["identified"] = game.LookupTextForTest.Contains(Localization.T("Game identified"));
                report["lookupText"] = game.LookupTextForTest;
                report["facts"] = game.FactsSummary();
                report["metadataMs"] = watch.ElapsedMilliseconds;
                report["screenshot"] = extra;
                RequestStopNow();
                await P13WaitIdleAsync(runTask, 15000);
                report["sourceUnchanged"] = P13Hash(source) == before;
                report["passed"] = (bool)report["earlyEventDuringExtraction"]
                    && (bool)report["extractionStillActiveAtCapture"]
                    && (bool)report["coverLoaded"] && (bool)report["identified"]
                    && (bool)report["sourceUnchanged"];
                WriteP13Report(reportPath, report);
                Close();
                return;
            }
            // mode == cancel
            long requestStart = watch.ElapsedMilliseconds;
            RequestStopNow();
            long cancelCallMs = watch.ElapsedMilliseconds - requestStart;
            bool immediateLog = activityLog.Snapshot("All").Any(e =>
                e.Text.Contains(Localization.T("Canceling: stopping current conversion…"),
                    StringComparison.OrdinalIgnoreCase));
            var ping = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            long pingEnqueuedAt = watch.ElapsedMilliseconds;
            DispatcherQueue.TryEnqueue(() => ping.TrySetResult(watch.ElapsedMilliseconds - pingEnqueuedAt));
            long uiPingMs;
            try { uiPingMs = await ping.Task.WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception) { uiPingMs = -1; }
            bool idle = await P13WaitIdleAsync(runTask, 15000);
            long cancelCompletedMs = watch.ElapsedMilliseconds;
            bool cleanupLogged = activityLog.Snapshot("All").Any(e =>
                e.Text.Contains("cleanup", StringComparison.OrdinalIgnoreCase)
                || e.Text.Contains("limpeza", StringComparison.OrdinalIgnoreCase)
                || e.Text.Contains("cleaning", StringComparison.OrdinalIgnoreCase));
            report["cancelCallMs"] = cancelCallMs;
            report["immediateLog"] = immediateLog;
            report["uiPingMs"] = uiPingMs;
            report["idle"] = idle;
            report["cancelCompletedMs"] = cancelCompletedMs;
            report["cleanupLogged"] = cleanupLogged;
            report["sourceUnchanged"] = P13Hash(source) == before;
            report["leftovers"] = P13NativeLeftovers(inputPath);
            report["outputChds"] = Directory.GetFiles(outputPath, "*.chd").Length;
            report["pendingTemps"] = Directory.GetFiles(outputPath, ".chdopt-*.tmp").Length;
            bool cancelOk = cancelCallMs < 500 && immediateLog && uiPingMs >= 0 && uiPingMs < 500
                && idle && (bool)report["sourceUnchanged"] && ((List<string>)report["leftovers"]).Count == 0
                && (int)report["outputChds"] == 0 && (int)report["pendingTemps"] == 0;
            // Restart the same conversion after cancellation without the test delay.
            ArchiveReader.TestChunkDelayMs = 0;
            string restartError = "";
            bool restartOk = false;
            if (cancelOk)
            {
                try
                {
                    var restartTask = StartAsync();
                    bool restartedIdle = await P13WaitIdleAsync(restartTask, 20000);
                    restartOk = restartedIdle && Directory.GetFiles(outputPath, "*.chd").Length > 0;
                    report["restartChds"] = Directory.GetFiles(outputPath, "*.chd").Length;
                }
                catch (Exception ex) { restartError = ex.Message; }
            }
            report["restartOk"] = restartOk;
            report["restartError"] = restartError;
            report["passed"] = cancelOk && restartOk;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            ArchiveReader.TestChunkDelayMs = 0;
            if (mode != "close")
            {
                WriteP13Report(reportPath, report);
                Close();
            }
        }
    }
}
