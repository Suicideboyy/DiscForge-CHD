using System.Text.Json;

sealed partial class MainWindow
{
    void QueueAnalysisLog(QueueAnalysisLogEvent ev, int generation)
    {
        if (closed || ev == null) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (closed || generation != analysisGeneration) return;
            LogQueueAnalysisEvent(ev);
        });
    }

    void LogQueueAnalysisEvent(QueueAnalysisLogEvent ev)
    {
        switch (ev.Kind)
        {
            case "plan":
                if (ev.StartupRestore)
                    AddActivity(Localization.T("Queue restored: ") + ev.Total + " "
                        + Localization.T(ev.Total == 1 ? "file" : "files") + ".", LogSeverity.Info);
                else
                    AddActivity(Localization.T("Queue analysis started: ") + ev.Total + " "
                        + Localization.T(ev.Total == 1 ? "file" : "files") + ".", LogSeverity.Info);
                AddActivity(Localization.T("Analyses reused from index: ") + ev.Reused + ".",
                    LogSeverity.Info);
                AddActivity(Localization.T("New files: ") + ev.NewCount + ".", LogSeverity.Info);
                AddActivity(Localization.T("Modified files: ") + ev.ModifiedCount + ".", LogSeverity.Info);
                if (ev.RemovedCount > 0)
                {
                    var names = ev.RemovedPaths.Take(20).Select(Path.GetFileName).ToList();
                    string suffix = ev.RemovedCount > names.Count
                        ? " … (+" + (ev.RemovedCount - names.Count) + ")" : "";
                    AddActivity(Localization.T("Removed files: ") + ev.RemovedCount + " · "
                        + string.Join(", ", names) + suffix, LogSeverity.Warning);
                }
                int pending = ev.NewCount + ev.ModifiedCount;
                if (pending > 0)
                    AddActivity(Localization.T("Analyzing new or modified files: ") + pending + ".",
                        LogSeverity.Step);
                else
                    AddActivity(Localization.T("No new or modified files; reused from index."),
                        LogSeverity.Info);
                break;
            case "file-start":
                AddActivity(Localization.T("Analyzing: ") + Path.GetFileName(ev.Path)
                    + " (" + Localization.T(ev.Modified ? "modified" : "new") + ")",
                    LogSeverity.Step);
                break;
            case "file-done":
                var item = ev.Item;
                if (item == null) break;
                string facts = (item.System.Length > 0 ? item.System : "—") + " · "
                    + (item.Media.Length > 0 ? item.Media : "—")
                    + (item.Serial.Length > 0 ? " · " + item.Serial : "");
                AddActivity(Localization.T("Media identification: ") + item.Name + " · " + facts
                    + (item.Valid ? "" : " · " + Localization.T("invalid") + ": "
                        + Localization.T(item.DetailKey)),
                    item.Valid ? LogSeverity.Info : LogSeverity.Warning);
                break;
        }
    }

    static void P162WriteReport(string path, Dictionary<string, object> report)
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

    async Task<bool> P162WaitIdle(int timeoutMs = 15000)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs
            && (analysisPending || selectionProbeActive || game.Busy || startupQueueTask?.IsCompleted == false))
            await Task.Delay(30);
        return !analysisPending && !selectionProbeActive && !game.Busy;
    }

    void WriteP162CloseReport()
    {
        if (string.IsNullOrWhiteSpace(p162CloseReportPath)) return;
        var report = new Dictionary<string, object>
        {
            ["passed"] = p162CloseWasAnalyzing,
            ["mode"] = "close-analysis",
            ["wasAnalyzing"] = p162CloseWasAnalyzing,
            ["analysisPendingAtClose"] = analysisPending,
            ["startupAutoRestoreStarted"] = startupAutoRestoreStarted,
            ["closed"] = closed,
            ["closeMs"] = p162CloseWatch.ElapsedMilliseconds,
            ["indexFileExists"] = File.Exists(Path.Combine(AppPaths.UserData, "analysis-index.json")),
            ["indexTempFiles"] = Directory.Exists(AppPaths.UserData)
                ? Directory.GetFiles(AppPaths.UserData, ".analysis-index.json.*.tmp").Length : 0,
            ["queueCount"] = queueItems.Count
        };
        P162WriteReport(p162CloseReportPath, report);
    }

    async Task RunP162CloseAnalysisTestAsync(string reportPath)
    {
        try
        {
            p162CloseReportPath = Path.GetFullPath(reportPath);
            p162CloseWatch.Restart();
            p162CloseWasAnalyzing = startupAutoRestoreStarted && analysisPending;
            await Task.Delay(15);
            Close();
        }
        catch (Exception ex)
        {
            P162WriteReport(reportPath, new Dictionary<string, object>
            {
                ["passed"] = false, ["error"] = ex.ToString()
            });
            Close();
        }
    }

    async Task RunP162StartupTestAsync(string reportPath)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        var watch = Stopwatch.StartNew();
        try
        {
            Task startup = startupQueueTask;
            if (startup != null)
            {
                try { await startup.WaitAsync(TimeSpan.FromSeconds(300)); } catch (Exception) { }
            }
            for (int i = 0; i < 1000 && analysisPending; i++) await Task.Delay(30);
            // Let the automatic selected-item probe finish (if any) so counters include it.
            await P162WaitIdle(30000);
            await Task.Delay(150);
            var idleStart = AppProcessRegistry.OwnTotals();
            await Task.Delay(1000);
            var idleEnd = AppProcessRegistry.OwnTotals();
            var diag = AnalysisDiagnostics.Snapshot();
            var logs = activityLog.Snapshot("All", 5000).Select(e => e.Text).ToList();
            var indexDiag = analysisIndex.Diagnostics();
            report["passed"] = true;
            report["queueCount"] = queueItems.Count;
            report["validCount"] = queueItems.Count(i => i.Valid);
            report["queueNames"] = queueItems.Take(10).Select(i => i.Name).ToList();
            report["indexCount"] = indexDiag.Count;
            report["indexBytes"] = indexDiag.Bytes;
            report["diagnostics"] = diag;
            report["idleReadBytes"] = (long)(idleEnd.Read >= idleStart.Read
                ? idleEnd.Read - idleStart.Read : 0);
            report["idleWriteBytes"] = (long)(idleEnd.Write >= idleStart.Write
                ? idleEnd.Write - idleStart.Write : 0);
            report["logLines"] = logs;
            report["status"] = status.Text;
            report["readyStatus"] = status.Text == Localization.T("Ready to start");
            report["running"] = running;
            report["analysisPending"] = analysisPending;
            report["selectionProbeActive"] = selectionProbeActive;
            report["gameBusy"] = game.Busy;
            report["indexWasRecovered"] = analysisIndex.WasRecovered;
            report["input"] = input.Text.Trim();
            report["output"] = output.Text.Trim();
            report["elapsedMs"] = watch.ElapsedMilliseconds;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            P162WriteReport(reportPath, report);
            Close();
        }
    }

    async Task RunP162UiTestAsync(string reportPath, string fixturesRoot, string screenshotDir)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        var watch = Stopwatch.StartNew();
        var transport = new P161ScriptedTransport();
        for (int i = 1; i <= 6; i++)
            transport.Register("SLUS-300" + i.ToString("D2"), "Auto Game " + i);
        string fullFixtures = Path.GetFullPath(fixturesRoot);
        string shotDir = string.IsNullOrWhiteSpace(screenshotDir) ? "" : Path.GetFullPath(screenshotDir);
        async Task Snap(string name)
        {
            if (shotDir.Length == 0) return;
            Directory.CreateDirectory(shotDir);
            await SaveSnapshotAsync(Path.Combine(shotDir, name));
        }
        try
        {
            await Task.Delay(900);
            var limiter = new HostRateLimiter(TimeSpan.Zero);
            var metadataService = new OnlineMetadataService(transport, limiter,
                TimeSpan.FromSeconds(3), 1, TimeSpan.Zero, TimeProvider.System);
            var coverService = new CoverService(transport, limiter, TimeSpan.FromSeconds(3), 1,
                TimeSpan.Zero, TimeProvider.System);
            OnlineServices.ReplaceForTest(metadataService, coverService);
            string outputDir = Path.Combine(Path.GetDirectoryName(fullFixtures) ?? fullFixtures,
                "p162-output");
            Directory.CreateDirectory(outputDir);
            loadingPreferences = true;
            try
            {
                suppressInputEvents = true;
                SetInputTextProgrammatic(fullFixtures);
                output.Text = outputDir;
                defaultOutput = outputDir;
            }
            finally { suppressInputEvents = false; loadingPreferences = false; }

            var analysisTask = AnalyzeQueueAsync();
            bool statusAnalyzingImmediately = analysisPending && status.Text == Localization.T("Analyzing queue…");
            await analysisTask;
            await Task.Delay(80);
            bool statusAnalyzingCleared = !analysisPending
                && status.Text != Localization.T("Analyzing queue…");
            int queueCount = queueItems.Count;
            bool firstIdentified = await P162WaitCondition(() =>
                queueItems.Count >= 6 && selectedQueueItem != null
                && game.FactsSummary().Contains("SLUS-30001")
                && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 10000);
            int requestsAfterFirst = transport.RequestCount;
            bool firstNoManual = !game.RetryVisibleForTest;

            var perItem = new List<Dictionary<string, object>>();
            bool allAutomatic = firstIdentified && firstNoManual;
            bool selectionEventsFired = true;
            for (int i = 2; i <= 6; i++)
            {
                string serial = "SLUS-300" + i.ToString("D2");
                var item = queueItems.FirstOrDefault(q =>
                    q.Name.Contains("Auto " + i.ToString("D0"), StringComparison.OrdinalIgnoreCase)
                    || q.Name.Contains("Auto " + i, StringComparison.OrdinalIgnoreCase));
                ListViewItem row = null;
                foreach (var candidate in queueList.Items.OfType<ListViewItem>())
                    if (item != null && ReferenceEquals(candidate.Tag, item)) { row = candidate; break; }
                bool rowFound = item != null && row != null;
                if (rowFound)
                {
                    queueList.SelectedItem = row;
                    await Task.Delay(35);
                }
                bool eventSelected = rowFound && ReferenceEquals(selectedQueueItem, item);
                if (!eventSelected) selectionEventsFired = false;
                int before = transport.RequestCount;
                bool identified = await P162WaitCondition(() =>
                    eventSelected && ReferenceEquals(selectedQueueItem, item)
                    && game.FactsSummary().Contains(serial)
                    && game.CoverLoadedForTest
                    && game.LookupTextForTest.Contains(Localization.T("Game identified")), 10000);
                int delta = transport.RequestCount - before;
                bool noManual = !game.RetryVisibleForTest;
                allAutomatic &= identified && noManual && delta >= 2 && delta <= 4;
                perItem.Add(new Dictionary<string, object>
                {
                    ["serial"] = serial, ["selected"] = eventSelected, ["identified"] = identified,
                    ["cover"] = game.CoverLoadedForTest, ["noManual"] = noManual,
                    ["requestsDelta"] = delta, ["facts"] = game.FactsSummary(),
                    ["lookup"] = game.LookupTextForTest
                });
                if (i == 2 || i == 6) await Snap("p162-auto-" + i + ".png");
            }
            bool idleOk = await P162WaitIdle(15000);
            await Task.Delay(150);
            bool noEncode = !running && !Directory.GetFiles(outputDir, "*.chd").Any()
                && !Directory.Exists(Path.Combine(fullFixtures, "temp"))
                && !activityLog.Snapshot("All").Any(e =>
                    e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
                    || e.Text.StartsWith("Encoder:", StringComparison.OrdinalIgnoreCase));
            var logTexts = activityLog.Snapshot("All").Select(e => e.Text).ToList();
            string joinedLogs = string.Join("\n", logTexts);
            bool logAnalysis = joinedLogs.Contains(Localization.T("Analysis completed."))
                && joinedLogs.Contains(Localization.T("Analyses reused from index: "));
            bool logLookup = joinedLogs.Contains(Localization.T("Consulting metadata: ") + "SLUS-30001")
                && joinedLogs.Contains(Localization.T("Loading cover: ") + "SLUS-30001")
                && joinedLogs.Contains(Localization.T("Cover loaded."));
            bool idleLogged = joinedLogs.Contains(Localization.T("Application idle."));
            bool readyFinal = status.Text == Localization.T("Ready to start");
            string indexPath = Path.Combine(AppPaths.UserData, "analysis-index.json");
            bool indexFile = File.Exists(indexPath) && analysisIndex.Count >= queueCount;
            long indexBytes = indexFile ? new FileInfo(indexPath).Length : 0;
            await Snap("p162-idle-ready.png");

            report["queueCount"] = queueCount;
            report["statusAnalyzingImmediately"] = statusAnalyzingImmediately;
            report["statusAnalyzingCleared"] = statusAnalyzingCleared;
            report["requestsAfterFirst"] = requestsAfterFirst;
            report["allAutomatic"] = allAutomatic;
            report["selectionEventsFired"] = selectionEventsFired;
            report["perItem"] = perItem;
            report["idleOk"] = idleOk;
            report["noEncode"] = noEncode;
            report["logAnalysis"] = logAnalysis;
            report["logLookup"] = logLookup;
            report["idleLogged"] = idleLogged;
            report["readyFinal"] = readyFinal;
            report["indexFile"] = indexFile;
            report["indexCount"] = analysisIndex.Count;
            report["indexBytes"] = indexBytes;
            report["requestsTotal"] = transport.RequestCount;
            report["requestList"] = transport.SnapshotRequests();
            report["logs"] = logTexts;
            report["timingMs"] = watch.ElapsedMilliseconds;
            report["passed"] = statusAnalyzingImmediately && statusAnalyzingCleared
                && queueCount == 6 && allAutomatic && selectionEventsFired
                && requestsAfterFirst >= 2 && requestsAfterFirst <= 4
                && idleOk && noEncode && logAnalysis && logLookup && idleLogged
                && readyFinal && indexFile;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            P162WriteReport(reportPath, report);
            Close();
        }
    }

    async Task<bool> P162WaitCondition(Func<bool> condition, int timeoutMs)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < timeoutMs) await Task.Delay(25);
        return condition();
    }

    async Task RunP162RealTestAsync(string reportPath, string folderPath, string screenshotDir)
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
        try
        {
            await Task.Delay(300);
            Task startup = startupQueueTask;
            if (startup != null)
            {
                try { await startup.WaitAsync(TimeSpan.FromSeconds(300)); } catch (Exception) { }
            }
            for (int i = 0; i < 1000 && analysisPending; i++) await Task.Delay(30);
            await P162WaitIdle(30000);
            await Task.Delay(120);
            var targets = new[]
            {
                "Batman - Vengeance",
                "Death by Degrees",
                "Crash Bandicoot - The Wrath of Cortex",
                "Dark Cloud 2",
                "Devil May Cry (USA)"
            };
            var selected = new List<QueueItem>();
            foreach (string name in targets)
            {
                var found = queueItems.FirstOrDefault(q =>
                    q.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
                if (found != null) selected.Add(found);
            }
            var items = new List<Dictionary<string, object>>();
            bool allIdentified = selected.Count >= 5;
            int index = 0;
            foreach (var item in selected)
            {
                ListViewItem row = null;
                foreach (var candidate in queueList.Items.OfType<ListViewItem>())
                    if (ReferenceEquals(candidate.Tag, item)) { row = candidate; break; }
                if (row == null) { allIdentified = false; continue; }
                queueList.SelectedItem = row;
                await Task.Delay(35);
                bool eventSelected = ReferenceEquals(selectedQueueItem, item);
                var itemWatch = Stopwatch.StartNew();
                bool TerminalLookup()
                {
                    string text = game.LookupTextForTest;
                    return text.Contains(Localization.T("Game identified"))
                        || text.Contains(Localization.T("Approximate match — not confirmed"))
                        || text.Contains(Localization.T("Game not found online"))
                        || text.Contains(Localization.T("Ambiguous result"))
                        || text.Contains(Localization.T("No internet connection"))
                        || text.Contains(Localization.T("Service temporarily unavailable"))
                        || text.Contains(Localization.T("Rate limit reached"))
                        || text.Contains(Localization.T("Invalid response from service"));
                }
                bool done = await P162WaitCondition(() =>
                    ReferenceEquals(selectedQueueItem, item)
                    && !selectionProbeActive && !game.Busy
                    && !game.LookupTextForTest.Contains(Localization.T("Querying online…"))
                    && TerminalLookup(), 30000);
                await P162WaitIdle(15000);
                await Task.Delay(100);
                bool identified = game.LookupTextForTest.Contains(Localization.T("Game identified"));
                bool cover = game.CoverLoadedForTest;
                allIdentified &= eventSelected && done && identified && cover;
                items.Add(new Dictionary<string, object>
                {
                    ["name"] = item.Name, ["serial"] = item.Serial, ["selected"] = eventSelected,
                    ["identified"] = identified, ["cover"] = cover,
                    ["lookup"] = game.LookupTextForTest, ["facts"] = game.FactsSummary(),
                    ["elapsedMs"] = itemWatch.ElapsedMilliseconds
                });
                index++;
                await Snap("p162-real-" + index.ToString("D2") + ".png");
            }
            var logs = activityLog.Snapshot("All", 5000).Select(e => e.Text).ToList();
            string joined = string.Join("\n", logs);
            bool logLookups = selected.All(s =>
                (!string.IsNullOrEmpty(s.Serial) && joined.Contains(Localization.T("Consulting metadata: ") + s.Serial))
                || joined.Contains(Localization.T("Consulting metadata: ") + s.TitleHint));
            bool noEncode = !running && !activityLog.Snapshot("All").Any(e =>
                e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                || e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase));
            bool idle = await P162WaitIdle(15000);
            await Task.Delay(150);
            var idleStart = AppProcessRegistry.OwnTotals();
            await Task.Delay(2000);
            var idleEnd = AppProcessRegistry.OwnTotals();
            long idleRead = idleEnd.Read >= idleStart.Read ? (long)(idleEnd.Read - idleStart.Read) : -1;
            long idleWrite = idleEnd.Write >= idleStart.Write ? (long)(idleEnd.Write - idleStart.Write) : -1;
            bool idleQuiet = idleRead >= 0 && idleWrite >= 0 && idleRead <= 65536 && idleWrite <= 65536;
            report["folder"] = Path.GetFullPath(folderPath);
            report["queueCount"] = queueItems.Count;
            report["selectedCount"] = selected.Count;
            report["items"] = items;
            report["allIdentified"] = allIdentified;
            report["logLookups"] = logLookups;
            report["noEncode"] = noEncode;
            report["idle"] = idle;
            report["idleReadBytes"] = idleRead;
            report["idleWriteBytes"] = idleWrite;
            report["idleQuiet"] = idleQuiet;
            report["analysisDiagnostics"] = AnalysisDiagnostics.Snapshot();
            report["logs"] = logs;
            report["timingMs"] = watch.ElapsedMilliseconds;
            report["passed"] = selected.Count >= 5 && allIdentified && logLookups && noEncode
                && idle && idleQuiet;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            P162WriteReport(reportPath, report);
            Close();
        }
    }
}
