using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using System.IO.Compression;
using System.Text.Json;

sealed partial class MainWindow
{
    void OpenCoverViewer()
    {
        if (closed) return;
        try
        {
            var snapshot = game.SnapshotForViewer();
            if (snapshot.Cover == null || snapshot.Cover.Length == 0) return;
            CloseCoverViewer();
            var viewer = new CoverViewerWindow(this, snapshot.Info, snapshot.Cover,
                snapshot.Width, snapshot.Height, snapshot.Format);
            coverViewer = viewer;
            viewer.Closed += (_, _) =>
            {
                if (ReferenceEquals(coverViewer, viewer))
                    coverViewer = null;
            };
            viewer.ShowOwned(this);
        }
        catch (Exception ex)
        {
            CoverViewerLog("Cover viewer failed: " + ex.Message);
        }
    }

    void CloseCoverViewer()
    {
        var viewer = coverViewer;
        coverViewer = null;
        if (viewer != null)
        {
            try { viewer.Close(); } catch (Exception) { }
        }
    }

    static bool VisualTreeContainsText(DependencyObject root, string text)
    {
        if (root == null) return false;
        if (root is TextBlock block && (block.Text ?? "").Contains(text, StringComparison.OrdinalIgnoreCase))
            return true;
        int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            if (VisualTreeContainsText(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i), text))
                return true;
        return false;
    }

    void CoverViewerLog(string message)
    {
        try
        {
            activityLog?.Add(Localization.T("Warning:") + " " + message, LogSeverity.Warning);
            logPanel?.Invalidate();
        }
        catch (Exception) { }
    }

    static byte[] BuildTestPng(int width, int height)
    {
        static uint Crc(byte[] data, int offset, int length)
        {
            uint crc = 0xFFFFFFFF;
            for (int i = 0; i < length; i++)
            {
                crc ^= data[offset + i];
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return ~crc;
        }
        static void Chunk(MemoryStream target, string type, byte[] payload)
        {
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            byte[] length = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
            target.Write(length);
            target.Write(typeBytes);
            target.Write(payload);
            byte[] crcInput = new byte[4 + payload.Length];
            typeBytes.CopyTo(crcInput, 0);
            payload.CopyTo(crcInput, 4);
            byte[] crc = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(crcInput, 0, crcInput.Length));
            target.Write(crc);
        }
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0, 4), (uint)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4, 4), (uint)height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 2; // RGB
        Chunk(output, "IHDR", ihdr);
        using var raw = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < width; x++)
            {
                raw.WriteByte((byte)(x * 31 % 256));
                raw.WriteByte((byte)(y * 47 % 256));
                raw.WriteByte(128);
            }
        }
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(z);
        }
        Chunk(output, "IDAT", compressed.ToArray());
        Chunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    async Task RunP15UiTestAsync(string reportPath, string fixtureRoot)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        var watch = Stopwatch.StartNew();
        try
        {
            await Task.Delay(900);
            string baseDir = Path.GetFullPath(fixtureRoot);
            Directory.CreateDirectory(baseDir);

            // Profile dropdown, effective settings and preset-to-Manual transition.
            report["profileSelectorCount"] = profileSelector.Items.Count;
            bool selectorAccessible = !string.IsNullOrWhiteSpace(AutomationProperties.GetName(profileSelector));
            SelectProfile(EncoderProfileKind.Ps2Performance, false);
            await Task.Delay(80);
            string ps2Summary = summaryText.Text;
            bool ps2Distinguishes = ps2Summary.Contains("CD:") && ps2Summary.Contains("DVD:")
                && ps2Summary.Contains(Localization.T("Verification"))
                && ps2Summary.Contains("Hunk");
            int presetHunk = EncoderProfiles.Find(EncoderProfileKind.Ps2Performance).Cd.Hunk;
            cdHunk.Value = 2448;
            await Task.Delay(80);
            bool switchedManual = selectedProfile == EncoderProfileKind.Manual;
            bool presetUnchanged = EncoderProfiles.Find(EncoderProfileKind.Ps2Performance).Cd.Hunk == presetHunk;
            SelectProfile(EncoderProfileKind.Ps2Performance, false);
            await Task.Delay(50);

            // Custom profile create/update/rename/delete through the single Save profile flow.
            ApplyPresetToControls(EncoderProfileKind.Ps2Performance);
            cdHunk.Value = 4896;
            await Task.Delay(50);
            var commitCreate = CommitSaveProfile("P15 UI Custom", false);
            await Task.Delay(50);
            bool customCreated = commitCreate.Ok && selectedProfile == EncoderProfileKind.Custom
                && customProfiles.Any(c => c.Name == "P15 UI Custom");
            string customId = selectedCustomId;
            cdHunk.Value = 7344;
            await Task.Delay(50);
            bool customDirtyFlag = customDirty;
            var commitUpdate = CommitSaveProfile("P15 UI Custom", true);
            await Task.Delay(50);
            var stored = customProfiles.FirstOrDefault(c => c.Id == customId);
            bool customUpdated = commitUpdate.Ok && stored != null && stored.CdHunk == 7344 && !customDirty;
            bool selectorHasCustom = profileOptions.Any(o => o.Label == "P15 UI Custom");
            bool customNameDirty = customDirty;
            var commitRename = CommitSaveProfile("P15 UI Custom Renamed", true);
            await Task.Delay(50);
            bool customRenamed = commitRename.Ok && customProfiles.Any(c => c.Id == customId
                && c.Name == "P15 UI Custom Renamed") && !customDirty;
            var commitBack = CommitSaveProfile("P15 UI Custom", true);
            await Task.Delay(50);
            bool customRenamedBack = commitBack.Ok && customProfiles.Any(c => c.Id == customId
                && c.Name == "P15 UI Custom") && !customDirty;
            // Unsaved custom edits must not enable deletion or alter the stored profile.
            bool deleteOffBefore = delete.IsChecked != true;
            cdHunk.Value = 9792;
            await Task.Delay(50);
            var storedAfterEdit = customProfiles.FirstOrDefault(c => c.Id == customId);
            bool deleteStillOff = delete.IsChecked != true && storedAfterEdit?.CdHunk == 7344;
            // Create a second temporary custom profile and delete it.
            var commitSecond = CommitSaveProfile("P15 Delete Me", false);
            await Task.Delay(50);
            bool secondCreated = commitSecond.Ok && customProfiles.Count(c => c.Name == "P15 Delete Me") == 1;
            CommitDeleteCustomProfile(selectedCustomId);
            await Task.Delay(50);
            bool secondDeleted = customProfiles.All(c => c.Name != "P15 Delete Me");
            // Reselect persistent custom and restore its stored values.
            var keep = customProfiles.FirstOrDefault(c => c.Id == customId);
            if (keep != null) SelectCustomProfile(keep, true);
            await Task.Delay(50);
            bool customReselected = selectedProfile == EncoderProfileKind.Custom
                && cdHunk.Value == 7344;

            // Delete-originals lives on main panel and requires explicit confirmation.
            bool deleteInMainPanel = IsVisualDescendant(delete, conversionCard);
            delete.IsChecked = true;
            await Task.Delay(50);
            bool deleteNeedsConfirm = delete.IsChecked != true && deleteConfirmPanel.Visibility == Visibility.Visible;
            ConfirmDeleteOption();
            await Task.Delay(50);
            bool deleteConfirmed = delete.IsChecked == true;
            delete.IsChecked = false;
            await Task.Delay(50);
            bool deleteUnchecked = delete.IsChecked != true && deleteConfirmPanel.Visibility == Visibility.Collapsed;

            // Settings > Performance holds single-origin thread/memory/CHDman controls.
            ShowPage(1);
            await Task.Delay(200);
            bool performanceHasControls = IsVisualDescendant(manualThreadsAuto, toolSettingsPage)
                && IsVisualDescendant(threads, toolSettingsPage)
                && IsVisualDescendant(extractionLimitCombo, toolSettingsPage)
                && IsVisualDescendant(chdmanSelectionCombo, toolSettingsPage)
                && IsVisualDescendant(chdmanPath, toolSettingsPage);
            bool performanceHasStatus = chdmanStatusText.Text.Contains(ChdmanSelector.MameVersion)
                && BundledTools.Selection != null
                && chdmanStatusText.Text.Contains(BundledTools.Selection.DisplayName)
                && chdmanStatusText.Text.Contains(BundledTools.Selection.Reason);
            bool compatible = ChdmanSelector.IsPreferenceAvailable(BundledTools.Cpu,
                ChdmanSelector.PreferenceAmdZen3);
            bool chdmanItemsOk = chdmanPreferenceKeys.Contains(ChdmanSelector.PreferenceAuto)
                && chdmanPreferenceKeys.Contains(ChdmanSelector.PreferenceGenericX64)
                && chdmanPreferenceKeys.Contains(ChdmanSelector.PreferenceAmdZen3) == compatible;
            // Force Generic x64 and back to Automatic, verifying persisted preference/selection.
            int genericIndex = chdmanPreferenceKeys.IndexOf(ChdmanSelector.PreferenceGenericX64);
            updatingChdmanSelection = true;
            try { if (genericIndex >= 0) chdmanSelectionCombo.SelectedIndex = genericIndex; }
            finally { updatingChdmanSelection = false; }
            await ApplyChdmanSelectionAsync();
            await Task.Delay(100);
            bool genericForced = SelectedChdmanPreference() == ChdmanSelector.PreferenceGenericX64
                && BundledTools.Selection != null
                && BundledTools.Selection.Variant == ChdmanVariant.GenericX64
                && BundledTools.Selection.Reason.Contains("User selected generic x64");

            // Leave persisted performance/custom/save-cover state for startup restore test.
            manualThreadsAuto.IsChecked = false;
            threads.Value = Math.Min(2, Math.Max(1, MachineInfo.LogicalProcessors));
            extractionLimitCombo.SelectedIndex = 1;
            saveCover.IsChecked = true;
            updatingChdmanSelection = true;
            try
            {
                chdmanSelectionCombo.SelectedIndex = chdmanPreferenceKeys.IndexOf(ChdmanSelector.PreferenceGenericX64);
            }
            finally { updatingChdmanSelection = false; }
            await ApplyChdmanSelectionAsync();
            SavePreferences();
            await Task.Delay(100);

            // Enlarged cover viewer from already loaded content (no network).
            ShowPage(0);
            await Task.Delay(120);
            int pngW = 320, pngH = 240;
            byte[] png = BuildTestPng(pngW, pngH);
            var viewerInfo = new GameInfo
            {
                Title = "P15 Viewer Title", Serial = "SLUS-00001", OriginalSerial = "SLUS-00001",
                System = "PS1", Type = "CD", Region = "NTSC-U", Year = "1997",
                ReleaseDate = "1997-09-30", Developer = "Studio", Publisher = "Publisher",
                Languages = "English", Genre = "Action", Revision = "1.0", DiscNumber = "1",
                MetadataProvider = "PSX Data Center", MetadataConfidence = "exact",
                Status = "READY", CurrentFormat = "ISO", SourceFormat = "ISO",
                SourceSize = 1048576, CurrentSize = 524288,
                Source = "PRIVATE_PATH_SHOULD_NOT_APPEAR", CoverUrl = "https://private.invalid/cover"
            };
            game.SetCoverForTest(png, viewerInfo);
            await Task.Delay(80);
            game.ActivateCoverForTest();
            await Task.Delay(350);
            var viewer = coverViewer;
            IntPtr mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            bool viewerOpened = viewer != null && !viewer.ClosedForTest;
            bool viewerOwner = viewer != null && viewer.OwnerHandleForTest == mainHwnd;
            bool viewerEnlarged = viewer != null && Math.Abs(viewer.ImageWidthForTest - pngW * 2) < 0.1
                && Math.Abs(viewer.ImageHeightForTest - pngH * 2) < 0.1
                && viewer.ImagePixelWidthForTest == pngW;
            bool viewerZoom = viewer != null && Math.Abs(viewer.ZoomForTest - 2.0) < 0.001
                && viewer.ZoomTextForTest.StartsWith("200%", StringComparison.Ordinal);
            bool viewerLayout = viewer != null && viewer.FitControlRemovedForTest
                && viewer.ImageScrollableForTest && viewer.MetadataColumnCountForTest >= 2;
            bool viewerRows = viewer != null && viewer.MetadataRowCountForTest >= 12;
            bool viewerEscape = viewer != null && viewer.EscapeWiredForTest
                && viewer.EscapeAcceleratorCountForTest == 1;
            bool viewerNoPrivate = !string.Join("|", CoverViewerInfo.BuildRows(viewerInfo)
                .SelectMany(r => new[] { r.LabelKey, r.Value })).Contains("PRIVATE_PATH");
            if (viewer != null)
            {
                viewer.InvokeEscapeForTest();
                await Task.Delay(250);
            }
            bool viewerClosed = coverViewer == null && (viewer == null || viewer.ClosedForTest);

            // Verify conversion still runs normally with all new UI state active.
            string inputDir = Path.Combine(baseDir, "input");
            string outputDir = Path.Combine(baseDir, "output");
            Directory.CreateDirectory(inputDir);
            Directory.CreateDirectory(outputDir);
            WriteSyntheticIso(Path.Combine(inputDir, "SLUS-00001.iso"), "PS1", "SLUS-00001");
            loadingPreferences = true;
            try
            {
                suppressInputEvents = true;
                SetInputTextProgrammatic(inputDir);
                output.Text = outputDir;
                defaultOutput = outputDir;
            }
            finally { suppressInputEvents = false; loadingPreferences = false; }
            await AnalyzeQueueAsync();
            SelectProfile(EncoderProfileKind.Ps1Performance, true);
            UpdateCompatibility();
            UpdateStartEnabled();
            UpdateProfileUi();
            var runTask = StartAsync();
            bool completed = false;
            for (int i = 0; i < 800 && !completed; i++)
            {
                await Task.Delay(25);
                completed = runTask.IsCompleted;
            }
            if (!runTask.IsCompleted)
            {
                RequestStopNow();
                await Task.WhenAny(runTask, Task.Delay(10000));
                throw new TimeoutException("P15 UI conversion did not complete.");
            }
            await runTask;
            bool converted = Directory.GetFiles(outputDir, "*.chd").Length == 1;

            report["selectorAccessible"] = selectorAccessible;
            report["ps2Distinguishes"] = ps2Distinguishes;
            report["switchedManual"] = switchedManual;
            report["presetUnchanged"] = presetUnchanged;
            report["customCreated"] = customCreated;
            report["customDirtyFlag"] = customDirtyFlag;
            report["customUpdated"] = customUpdated;
            report["selectorHasCustom"] = selectorHasCustom;
            report["customNameDirty"] = customNameDirty;
            report["customRenamed"] = customRenamed;
            report["customRenamedBack"] = customRenamedBack;
            report["deleteOffBefore"] = deleteOffBefore;
            report["deleteStillOff"] = deleteStillOff;
            report["secondCreated"] = secondCreated;
            report["secondDeleted"] = secondDeleted;
            report["customReselected"] = customReselected;
            report["deleteInMainPanel"] = deleteInMainPanel;
            report["deleteNeedsConfirm"] = deleteNeedsConfirm;
            report["deleteConfirmed"] = deleteConfirmed;
            report["deleteUnchecked"] = deleteUnchecked;
            report["performanceHasControls"] = performanceHasControls;
            report["performanceHasStatus"] = performanceHasStatus;
            report["chdmanItemsOk"] = chdmanItemsOk;
            report["genericForced"] = genericForced;
            report["viewerOpened"] = viewerOpened;
            report["viewerOwner"] = viewerOwner;
            report["viewerEnlarged"] = viewerEnlarged;
            report["viewerZoom"] = viewerZoom;
            report["viewerLayout"] = viewerLayout;
            report["viewerOriginal"] = viewerEnlarged;
            report["viewerPixelWidth"] = viewer?.ImagePixelWidthForTest ?? -1;
            report["viewerRows"] = viewerRows;
            report["viewerEscape"] = viewerEscape;
            report["viewerNoPrivate"] = viewerNoPrivate;
            report["viewerClosed"] = viewerClosed;
            report["converted"] = converted;
            report["customCount"] = customProfiles.Count;
            report["saveProfileButtonVisible"] = IsVisualDescendant(saveProfileButton, conversionCard);
            report["compressionToggleVisible"] = IsVisualDescendant(compressionToggle, conversionCard);
            report["customSectionRemoved"] = !VisualTreeContainsText(manualPanel, "Custom profiles")
                && !VisualTreeContainsText(conversionCard, "Custom profiles");
            report["timingMs"] = watch.ElapsedMilliseconds;
            bool passed = selectorAccessible && ps2Distinguishes && switchedManual && presetUnchanged
                && customCreated && customDirtyFlag && customUpdated && selectorHasCustom
                && customRenamed && customRenamedBack
                && IsVisualDescendant(saveProfileButton, conversionCard)
                && IsVisualDescendant(compressionToggle, conversionCard)
                && !VisualTreeContainsText(conversionCard, "Custom profiles")
                && deleteOffBefore && deleteStillOff && secondCreated && secondDeleted && customReselected
                && deleteInMainPanel && deleteNeedsConfirm && deleteConfirmed && deleteUnchecked
                && performanceHasControls && performanceHasStatus && chdmanItemsOk && genericForced
                && viewerOpened && viewerOwner && viewerEnlarged && viewerZoom && viewerLayout
                && viewerRows && viewerEscape && viewerNoPrivate && viewerClosed && converted;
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
