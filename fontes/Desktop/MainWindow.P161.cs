using System.Text.Json;

sealed partial class MainWindow
{
    async Task<bool> P161WaitUntil(Func<bool> condition, int timeoutMs = 8000)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
            await Task.Delay(25);
        return condition();
    }

    async Task<bool> P161Select(QueueItem target)
    {
        ListViewItem row = null;
        foreach (var item in queueList.Items.OfType<ListViewItem>())
            if (ReferenceEquals(item.Tag, target)) { row = item; break; }
        if (row == null) return false;
        suppressQueueSelection = false;
        queueList.SelectedItem = row;
        await Task.Delay(40);
        if (!ReferenceEquals(selectedQueueItem, target))
        {
            selectedQueueItem = target;
            UpdateSelectedGame();
        }
        return true;
    }

    QueueItem P161Item(string contains) => queueItems.FirstOrDefault(i =>
        i.Name.Contains(contains, StringComparison.OrdinalIgnoreCase));

    async Task RunP161UiTestAsync(string reportPath, string fixturesRoot, string screenshotDir)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        var watch = Stopwatch.StartNew();
        var transport = new P161ScriptedTransport();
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

            bool legacyPreservedBefore = customProfiles.Any(c => c.Name == "Legacy Kept");
            string outputDir = Path.Combine(Path.GetDirectoryName(fullFixtures) ?? fullFixtures, "p161-output");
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
            await AnalyzeQueueAsync();
            await Task.Delay(80);
            int queueCount = queueItems.Count;
            bool arcOneSelected = await P161WaitUntil(() =>
                game.FactsSummary().Contains("Arc One Game") && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 8000);
            await Snap("p161-idle-arc-one.png");
            int requestsAfterIdle = transport.RequestCount;
            var arcOne = P161Item("Arc One");
            bool noEncodeIdle = !running && !Directory.GetFiles(outputDir, "*.chd").Any()
                && !Directory.Exists(Path.Combine(fullFixtures, "temp"));
            bool noEncodeLog = !activityLog.Snapshot("All").Any(e =>
                e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                || e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
                || e.Text.StartsWith("Encoder:", StringComparison.OrdinalIgnoreCase));
            bool arcOneLocal = arcOne != null && arcOne.System == "PS1"
                && arcOne.Serial == "SLUS-00594" && arcOne.Media == "CD";
            bool arcOneFacts = game.FactsSummary().Contains("SLUS-00594")
                && game.FactsSummary().Contains("PS1");
            bool boundedInitialRequests = queueCount >= 15 && requestsAfterIdle > 0
                && requestsAfterIdle <= 5;

            // Rapid selection change cancels the obsolete slow lookup/probe.
            transport.SlowUrlFragment = "/psx2/games2/SLUS-00002.html";
            var slowItem = P161Item("SLUS-00002");
            var twoItem = P161Item("Arc Two");
            bool slowSelected = slowItem != null && await P161Select(slowItem);
            bool slowRequestStarted = await P161WaitUntil(() => transport.SnapshotRequests().Any(u =>
                u.Contains("SLUS-00002.html", StringComparison.OrdinalIgnoreCase)), 5000);
            bool twoSelected = twoItem != null && await P161Select(twoItem);
            bool twoIdentified = await P161WaitUntil(() =>
                game.FactsSummary().Contains("Arc Two Game")
                && game.FactsSummary().Contains("SLUS-20001")
                && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 8000);
            await Task.Delay(850);
            bool twoStillCurrent = ReferenceEquals(selectedQueueItem, twoItem)
                && game.FactsSummary().Contains("Arc Two Game")
                && !game.FactsSummary().Contains("Internal Name Game");
            bool slowCancelled = transport.CancelledSlow >= 1;
            transport.SlowUrlFragment = "";
            await Snap("p161-rapid-switch-arc-two.png");

            // No serial/header: fallback to normalized title + platform + region.
            var fallbackItem = P161Item("No Header Fallback");
            bool fallbackSelected = fallbackItem != null && await P161Select(fallbackItem);
            bool fallbackIdentified = await P161WaitUntil(() =>
                game.FactsSummary().Contains("Fallback Game")
                && game.FactsSummary().Contains("SLUS-20002")
                && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 8000);
            bool fallbackRegion = fallbackItem != null && fallbackItem.Region == "NTSC-U";
            bool fallbackTitleIndexUsed = transport.SnapshotRequests().Any(u =>
                u.Contains("ulist2.html", StringComparison.OrdinalIgnoreCase));
            string fallbackDebug = fallbackItem == null ? "no-item"
                : $"sys={fallbackItem.System};ser={fallbackItem.Serial};probed={fallbackItem.Probed};"
                  + $"profile={SelectedProfileId()};auto={autoIdentify.IsChecked};online={online.IsChecked};"
                  + $"lookup={game.LookupTextForTest};facts={game.FactsSummary()}";

            // Approximate title match remains explicitly unconfirmed.
            var approxItem = P161Item("Arc Threee");
            bool approxSelected = approxItem != null && await P161Select(approxItem);
            bool approxFlagged = await P161WaitUntil(() =>
                game.LookupTextForTest.Contains(Localization.T("Approximate match — not confirmed"))
                && game.RetryVisibleForTest && game.TitleSearchVisibleForTest, 8000);
            bool approxNotConfirmed = !game.FactsSummary().Contains("Three Dev");
            string approxDebug = $"lookup={game.LookupTextForTest};facts={game.FactsSummary()};"
                + $"retry={game.RetryVisibleForTest};search={game.TitleSearchVisibleForTest}";

            // Internal-name serial without a readable disc header.
            var nameItem = P161Item("SLUS-00002");
            bool nameSelected = nameItem != null && await P161Select(nameItem);
            bool nameIdentified = await P161WaitUntil(() =>
                game.FactsSummary().Contains("Internal Name Game")
                && game.FactsSummary().Contains("SLUS-00002")
                && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 8000);
            bool nameSerialFromEntry = nameItem != null && nameItem.Serial == "SLUS-00002";

            // CUE + RAW BIN inside archive.
            var cueItem = P161Item("Cue Archive");
            bool cueSelected = cueItem != null && await P161Select(cueItem);
            bool cueIdentified = await P161WaitUntil(() =>
                game.FactsSummary().Contains("Cue Game")
                && game.FactsSummary().Contains("SLUS-00003")
                && game.CoverLoadedForTest
                && game.LookupTextForTest.Contains(Localization.T("Game identified")), 8000);
            bool cueLocal = cueItem != null && cueItem.System == "PS1"
                && cueItem.Serial == "SLUS-00003" && cueItem.Media == "CD";

            // Offline: local identification still works and conversion is unaffected.
            transport.Offline = true;
            var offlineItem = P161Item("Offline Arc");
            bool offlineSelected = offlineItem != null && await P161Select(offlineItem);
            bool offlineIdentified = await P161WaitUntil(() =>
                offlineItem != null && offlineItem.System == "PS1"
                && offlineItem.Serial == "SLUS-00595"
                && game.FactsSummary().Contains("SLUS-00595")
                && game.LookupTextForTest.Contains(Localization.T("No internet connection")), 8000);
            bool offlineNoCover = !game.CoverLoadedForTest;
            transport.Offline = false;

            bool noEncodeSelection = !running && !Directory.GetFiles(outputDir, "*.chd").Any()
                && !Directory.Exists(Path.Combine(fullFixtures, "temp"))
                && !activityLog.Snapshot("All").Any(e =>
                    e.Text.Contains("Encoding", StringComparison.OrdinalIgnoreCase)
                    || e.Text.Contains("Compressing", StringComparison.OrdinalIgnoreCase)
                    || e.Text.StartsWith("Encoder:", StringComparison.OrdinalIgnoreCase));

            // Custom profile UI: one Save profile button, no separate section, dialog present.
            ShowPage(0);
            await Task.Delay(100);
            SelectProfile(EncoderProfileKind.Ps2Performance, true);
            await Task.Delay(40);
            int presetHunk = EncoderProfiles.Find(EncoderProfileKind.Ps2Performance).Cd.Hunk;
            bool saveButtonBesideSelector = IsVisualDescendant(saveProfileButton, conversionCard)
                && saveProfileButton.ActualWidth > 0
                && !VisualTreeContainsText(conversionCard, "Custom profiles");
            var dialogPreview = CreateSaveProfileDialogForTest(out var dialogNameBox, out _);
            bool dialogAsksName = dialogPreview.Title as string == Localization.T("Save profile")
                && dialogNameBox != null && !string.IsNullOrWhiteSpace(dialogNameBox.Text);
            cdHunk.Value = 4896;
            await Task.Delay(50);
            bool presetEditManual = selectedProfile == EncoderProfileKind.Manual;
            var create = CommitSaveProfile("P161 Custom", false);
            await Task.Delay(50);
            bool customCreated = create.Ok && selectedProfile == EncoderProfileKind.Custom
                && customProfiles.Any(c => c.Name == "P161 Custom")
                && profileOptions.Any(o => o.Label == "P161 Custom");
            string customId = selectedCustomId;
            var dialogCustom = CreateSaveProfileDialogForTest(out _, out var deleteButton);
            bool customDialogHasUpdateAndDelete = dialogCustom.PrimaryButtonText
                    == Localization.T("Update profile")
                && dialogCustom.SecondaryButtonText == Localization.T("Save as new profile")
                && deleteButton != null;
            cdHunk.Value = 7344;
            await Task.Delay(50);
            bool customDirtyBeforeUpdate = customDirty;
            var update = CommitSaveProfile("P161 Custom", true);
            await Task.Delay(50);
            var updatedCustom = customProfiles.FirstOrDefault(c => c.Id == customId);
            bool customUpdated = update.Ok && updatedCustom != null && updatedCustom.CdHunk == 7344
                && !customDirty;
            var rename = CommitSaveProfile("P161 Custom Renamed", true);
            await Task.Delay(50);
            bool customRenamed = rename.Ok && customProfiles.Any(c => c.Id == customId
                && c.Name == "P161 Custom Renamed")
                && profileOptions.Any(o => o.Label == "P161 Custom Renamed");
            var second = CommitSaveProfile("P161 Delete Me", false);
            await Task.Delay(40);
            string secondId = selectedCustomId;
            bool secondCreated = second.Ok && customProfiles.Any(c => c.Name == "P161 Delete Me");
            CommitDeleteCustomProfile(secondId);
            await Task.Delay(40);
            bool secondDeleted = customProfiles.All(c => c.Name != "P161 Delete Me");
            var keep = customProfiles.FirstOrDefault(c => c.Id == customId);
            if (keep != null) SelectCustomProfile(keep, true);
            await Task.Delay(40);
            bool presetNeverOverwritten = EncoderProfiles.Find(EncoderProfileKind.Ps2Performance).Cd.Hunk
                    == presetHunk
                && EncoderProfiles.Find(EncoderProfileKind.Ps2Performance).NameKey == "PS2: Performance";
            bool legacyPreservedAfter = customProfiles.Any(c => c.Name == "Legacy Kept");
            SavePreferences();

            // Layout: expanded/collapsed, internal scroll, no overlap with processing/log.
            if (!compressionOptionsExpanded)
            {
                ToggleCompressionOptions();
                await Task.Delay(60);
            }
            bool layoutAtAllSizes = true;
            var sizeDetails = new List<string>();
            foreach (var (w, h) in new[] { (1280, 720), (1366, 768), (620, 900), (2560, 1440) })
            {
                AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
                await Task.Delay(280);
                AssertNoHorizontalOverflow(workspace, $"p161-{w}x{h}");
                AssertNoPanelOverlap($"p161-{w}x{h}");
                AssertProcessingAndLogVisible($"p161-{w}x{h}");
                bool controlsOk = IsVisualDescendant(manualPanel, compressionOptionsScroll)
                    && compressionOptionsScroll.Visibility == Visibility.Visible
                    && compressionOptionsScroll.ActualHeight > 0
                    && compressionOptionsScroll.MaxHeight > 0
                    && saveProfileButton.ActualWidth > 0 && profileSelector.ActualWidth > 0
                    && delete.ActualWidth > 0;
                if (!controlsOk) layoutAtAllSizes = false;
                sizeDetails.Add($"{w}x{h}:scroll={Math.Round(compressionOptionsScroll.ActualHeight)}/"
                    + $"{Math.Round(compressionOptionsScroll.ScrollableHeight)}");
                if (w <= 1366 || w >= 2560) await Snap($"p161-expanded-{w}x{h}.png");
            }
            AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 720));
            await Task.Delay(280);
            bool internalScrollNeeded = compressionOptionsScroll.ScrollableHeight > 0;
            if (internalScrollNeeded)
            {
                compressionOptionsScroll.ChangeView(null, Math.Min(80, compressionOptionsScroll.ScrollableHeight),
                    null, true);
                await Task.Delay(80);
            }
            bool scrollWorks = !internalScrollNeeded || compressionOptionsScroll.VerticalOffset > 0;
            compressionOptionsScroll.ChangeView(null, 0, null, true);
            ToggleCompressionOptions();
            await Task.Delay(150);
            bool collapsedState = !compressionOptionsExpanded
                && manualPanel.Visibility == Visibility.Collapsed
                && compressionOptionsScroll.Visibility == Visibility.Collapsed
                && profileSelector.Visibility == Visibility.Visible
                && saveProfileButton.Visibility == Visibility.Visible
                && delete.Visibility == Visibility.Visible
                && summaryTitle.Text == Localization.T("Effective configuration")
                && summaryText.Text.Contains("CD:") && summaryText.Text.Contains("DVD:")
                && !summaryText.Text.Contains(Localization.T("Threads"));
            AssertNoHorizontalOverflow(workspace, "p161-collapsed");
            AssertNoPanelOverlap("p161-collapsed");
            AssertProcessingAndLogVisible("p161-collapsed");
            await Snap("p161-collapsed-1280x720.png");
            var persistedCollapsed = AppPreferences.LoadOrNew(PreferencesPath, out _,
                out _, out _);
            bool collapsedPersisted = persistedCollapsed.CompressionOptionsExpanded is false;
            await Snap("p161-expanded-1280x720.png");
            bool toggleLabelCollapsed = AppIcons.ButtonText(compressionToggle)
                == Localization.T("Show compression options");
            ToggleCompressionOptions();
            await Task.Delay(100);
            bool expandedAgain = compressionOptionsExpanded
                && manualPanel.Visibility == Visibility.Visible
                && AppIcons.ButtonText(compressionToggle) == Localization.T("Hide compression options");
            SavePreferences();

            report["queueCount"] = queueCount;
            report["arcOneSelected"] = arcOneSelected;
            report["requestsAfterIdle"] = requestsAfterIdle;
            report["boundedInitialRequests"] = boundedInitialRequests;
            report["arcOneLocal"] = arcOneLocal;
            report["arcOneFacts"] = arcOneFacts;
            report["noEncodeIdle"] = noEncodeIdle;
            report["noEncodeLog"] = noEncodeLog;
            report["noEncodeSelection"] = noEncodeSelection;
            report["slowSelected"] = slowSelected;
            report["slowRequestStarted"] = slowRequestStarted;
            report["twoSelected"] = twoSelected;
            report["twoIdentified"] = twoIdentified;
            report["twoStillCurrent"] = twoStillCurrent;
            report["slowCancelled"] = slowCancelled;
            report["fallbackSelected"] = fallbackSelected;
            report["fallbackIdentified"] = fallbackIdentified;
            report["fallbackRegion"] = fallbackRegion;
            report["fallbackTitleIndexUsed"] = fallbackTitleIndexUsed;
            report["fallbackDebug"] = fallbackDebug;
            report["requestList"] = transport.SnapshotRequests();
            report["approxSelected"] = approxSelected;
            report["approxFlagged"] = approxFlagged;
            report["approxNotConfirmed"] = approxNotConfirmed;
            report["approxDebug"] = approxDebug;
            report["nameSelected"] = nameSelected;
            report["nameIdentified"] = nameIdentified;
            report["nameSerialFromEntry"] = nameSerialFromEntry;
            report["cueSelected"] = cueSelected;
            report["cueIdentified"] = cueIdentified;
            report["cueLocal"] = cueLocal;
            report["offlineSelected"] = offlineSelected;
            report["offlineIdentified"] = offlineIdentified;
            report["offlineNoCover"] = offlineNoCover;
            report["legacyPreservedBefore"] = legacyPreservedBefore;
            report["saveButtonBesideSelector"] = saveButtonBesideSelector;
            report["dialogAsksName"] = dialogAsksName;
            report["presetEditManual"] = presetEditManual;
            report["customCreated"] = customCreated;
            report["customDialogHasUpdateAndDelete"] = customDialogHasUpdateAndDelete;
            report["customDirtyBeforeUpdate"] = customDirtyBeforeUpdate;
            report["customUpdated"] = customUpdated;
            report["customRenamed"] = customRenamed;
            report["secondCreated"] = secondCreated;
            report["secondDeleted"] = secondDeleted;
            report["presetNeverOverwritten"] = presetNeverOverwritten;
            report["legacyPreservedAfter"] = legacyPreservedAfter;
            report["layoutAtAllSizes"] = layoutAtAllSizes;
            report["sizeDetails"] = sizeDetails;
            report["internalScrollNeeded"] = internalScrollNeeded;
            report["scrollWorks"] = scrollWorks;
            report["collapsedState"] = collapsedState;
            report["collapsedPersisted"] = collapsedPersisted;
            report["toggleLabelCollapsed"] = toggleLabelCollapsed;
            report["expandedAgain"] = expandedAgain;
            report["requestsTotal"] = transport.RequestCount;
            report["timingMs"] = watch.ElapsedMilliseconds;
            bool passed = arcOneSelected && boundedInitialRequests && arcOneLocal && arcOneFacts
                && noEncodeIdle && noEncodeLog && noEncodeSelection
                && slowSelected && slowRequestStarted && twoSelected && twoIdentified
                && twoStillCurrent && slowCancelled
                && fallbackSelected && fallbackIdentified && fallbackRegion && fallbackTitleIndexUsed
                && approxSelected && approxFlagged && approxNotConfirmed
                && nameSelected && nameIdentified && nameSerialFromEntry
                && cueSelected && cueIdentified && cueLocal
                && offlineSelected && offlineIdentified && offlineNoCover
                && legacyPreservedBefore && saveButtonBesideSelector && dialogAsksName
                && presetEditManual && customCreated && customDialogHasUpdateAndDelete
                && customDirtyBeforeUpdate && customUpdated && customRenamed
                && secondCreated && secondDeleted && presetNeverOverwritten && legacyPreservedAfter
                && layoutAtAllSizes && scrollWorks && collapsedState && collapsedPersisted
                && toggleLabelCollapsed && expandedAgain;
            report["passed"] = passed;
        }
        catch (Exception ex)
        {
            report["error"] = ex.ToString();
        }
        finally
        {
            try
            {
                string full = Path.GetFullPath(reportPath);
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(full, JsonSerializer.Serialize(report,
                    new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
            catch (Exception) { }
            Close();
        }
    }
}
