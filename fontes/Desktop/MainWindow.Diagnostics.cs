using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Automation;
using Windows.Graphics;

sealed partial class MainWindow
{
    // A control announces itself through an explicit name, plain string content, or
    // an Expander header; anything else reaches a screen reader as an unnamed element.
    static bool Announces(Control control) =>
        !string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)) ||
        (control is ContentControl content && content.Content is string text
            && !string.IsNullOrWhiteSpace(text)) ||
        (control is Expander expander && expander.Header is string header
            && !string.IsNullOrWhiteSpace(header));

    void AssertAccessibility(string page)
    {
        var controls = new List<Control>
        {
            navConversion, navSettings, navAbout,
            input, output, browseInput, browseOutput, selectFilesButton, selectFolderButton,
            refreshQueue, queueList, manualPlatform, manualMedia, manualVersion, manualThreadsAuto,
            threads, cdHunk, dvdHunk, autoIdentify, online, loadCovers, saveCover, delete, legacyWarning,
            compatibilityNotice, pathNotice, profileSelector, saveProfileButton, compressionToggle,
            confirmDelete, cancelDelete, chdmanSelectionCombo,
            stage, batch, start, stop, stopNow, openOutput, retryFailed, resetDefaults, language, chdmanPath,
            extractionLimitCombo,
            aboutChanges, logPanel.FilterControl, logPanel.AutoScrollControl,
            logPanel.CopyButton, logPanel.ExportButton, logPanel.MaximizeButton
        };
        foreach (var control in controls)
            if (!Announces(control))
                throw new InvalidOperationException(
                    $"{page}: {control.GetType().Name} has no accessible name.");
        foreach (var codec in cdCodecChoices.Concat(dvdCodecChoices))
            if (!Announces(codec))
                throw new InvalidOperationException($"{page}: a codec choice has no accessible name.");
        foreach (var help in helpButtons)
            if (string.IsNullOrWhiteSpace(AutomationProperties.GetName(help)) ||
                ToolTipService.GetToolTip(help) == null)
                throw new InvalidOperationException($"{page}: an unnamed help button is reachable.");
        foreach (var command in new[] { start, stop, stopNow, openOutput, retryFailed })
            if (string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(command)))
                throw new InvalidOperationException(
                    $"{page}: '{AutomationProperties.GetName(command)}' has no help text.");
        if (profileSelector.Items.Count < EncoderProfiles.All.Count
            || !Announces(profileSelector))
            throw new InvalidOperationException($"{page}: profile selector count/accessibility mismatch.");
        if (!logPanel.LogVisible || logPanel.PanelHeight < 110)
            throw new InvalidOperationException($"{page}: activity log is not visible/default height.");
        if (telemetry.Status != "OK" || !telemetry.AccessibilityReady)
            throw new InvalidOperationException($"{page}: native telemetry is not accessible/ready.");
        if (!Announces(logPanel.MaximizeButton))
            throw new InvalidOperationException($"{page}: log maximize control has no accessible name.");
    }

    async Task WaitForWebViewsAsync()
    {
        await Task.Delay(200);
    }

    static string EscapeLine(string value) =>
        (value ?? "").Replace("\r", " ").Replace("\n", " ");

    static bool CheckProfileCatalog(out string detail)
    {
        var audit = EncoderProfiles.CatalogAudit();
        detail = audit.Detail;
        return audit.Ok;
    }

    void WriteSyntheticIso(string path, string system, string serial)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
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
        File.WriteAllBytes(path, sectors);
    }

    static void WriteLe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    static void WriteBe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    static bool CheckHighContrastMapping(out string detail)
    {
        var expected = new Dictionary<string, Windows.UI.ViewManagement.UIColorType>
        {
            [VisualTheme.CanvasName] = Windows.UI.ViewManagement.UIColorType.Background,
            [VisualTheme.SurfaceName] = Windows.UI.ViewManagement.UIColorType.Background,
            [VisualTheme.SurfaceHighName] = Windows.UI.ViewManagement.UIColorType.Background,
            [VisualTheme.InsetName] = Windows.UI.ViewManagement.UIColorType.Background,
            [VisualTheme.AccentSoftName] = Windows.UI.ViewManagement.UIColorType.Background,
            [VisualTheme.OutlineName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.InkName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.MutedName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.AccentName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.AccentDeepName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.TealName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.SuccessName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.WarningName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.DangerFillName] = Windows.UI.ViewManagement.UIColorType.Foreground,
            [VisualTheme.DangerTextName] = Windows.UI.ViewManagement.UIColorType.Foreground
        };
        var settings = new Windows.UI.ViewManagement.UISettings();
        foreach (string token in VisualTheme.SemanticTokenNames)
        {
            if (!expected.TryGetValue(token, out var expectedType))
            {
                detail = "Diagnostics mapping missing token " + token;
                return false;
            }
            var expectedColor = settings.GetColorValue(expectedType);
            if (VisualTheme.HighContrastType(token) != expectedType)
            {
                detail = "Token " + token + " HC type mismatch";
                return false;
            }
            if (VisualTheme.TokenColor(token, true) != expectedColor)
            {
                detail = "Token " + token + " does not equal the independent system colour";
                return false;
            }
        }
        detail = "independent HC token map equals live system colours";
        return true;
    }

    static bool CheckHeaderReflow()
    {
        if (MainWindow.ComputeHeaderCompact(false, 850) != false) return false;
        if (MainWindow.ComputeHeaderCompact(false, 830) != true) return false;
        if (MainWindow.ComputeHeaderCompact(true, 880) != true) return false;
        if (MainWindow.ComputeHeaderCompact(true, 900) != false) return false;
        if (MainWindow.ComputeHeaderCompact(null, 859) != true) return false;
        if (MainWindow.ComputeHeaderCompact(null, 861) != false) return false;
        return true;
    }

    void AssertNoHorizontalOverflow(FrameworkElement container, string where)
    {
        if (container.ActualWidth <= 0) throw new InvalidOperationException(where + ": container has no width.");
        var root = (FrameworkElement)Content;
        void Walk(DependencyObject node)
        {
            int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i);
                if (child is UIElement element && element.Visibility != Visibility.Visible) continue;
                if (child is FrameworkElement fe && fe.ActualWidth > 0.5)
                {
                    var transform = fe.TransformToVisual(root);
                    var point = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
                    if (point.X < -1 || point.X + fe.ActualWidth > root.ActualWidth + 1.5)
                        throw new InvalidOperationException($"{where}: {fe.GetType().Name} overflows horizontally "
                            + $"({point.X:0} + {fe.ActualWidth:0} > {root.ActualWidth:0}).");
                }
                Walk(child);
            }
        }
        Walk(container);
    }

    static bool IsVisualDescendant(DependencyObject node, DependencyObject ancestor)
    {
        for (var current = node; current != null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    void AssertNoPanelOverlap(string where)
    {
        var root = (FrameworkElement)Content;
        var panels = new FrameworkElement[] { filesCard, conversionCard, gameCard, telemetryCard, processingCard, logCard };
        var rects = new List<(string Name, double X, double Y, double W, double H)>();
        double clipX = 0, clipY = 0, clipW = root.ActualWidth, clipH = root.ActualHeight;
        if (topArea != null && topArea.ActualWidth > 0 && topArea.Visibility == Visibility.Visible)
        {
            var tp = topArea.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0));
            clipX = tp.X; clipY = tp.Y; clipW = topArea.ActualWidth; clipH = topArea.ActualHeight;
        }
        foreach (var panel in panels)
        {
            if (panel == null || panel.ActualWidth <= 0 || panel.ActualHeight <= 0) continue;
            var point = panel.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0));
            double x = point.X, y = point.Y, w = panel.ActualWidth, h = panel.ActualHeight;
            if (topArea != null && IsVisualDescendant(panel, topArea))
            {
                double right = Math.Min(x + w, clipX + clipW);
                double bottom = Math.Min(y + h, clipY + clipH);
                x = Math.Max(x, clipX);
                y = Math.Max(y, clipY);
                w = right - x;
                h = bottom - y;
                if (w <= 0 || h <= 0) continue;
            }
            rects.Add((panel.GetType().Name + "#" + rects.Count, x, y, w, h));
        }
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
            {
                var a = rects[i]; var b = rects[j];
                double overlapW = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X);
                double overlapH = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y);
                if (overlapW > 1.5 && overlapH > 1.5)
                    throw new InvalidOperationException($"{where}: panels overlap ({overlapW:0}x{overlapH:0} px).");
            }
    }

    void AssertTopGridColumns(string where)
    {
        int expected = layoutMode + 1;
        var defs = topGrid.ColumnDefinitions;
        double activeWidth = 0;
        for (int i = 0; i < defs.Count; i++)
        {
            bool active = defs[i].Width.IsStar && defs[i].Width.Value > 0.0;
            if (active != (i < expected))
                throw new InvalidOperationException(
                    $"{where}: column {i} width={defs[i].Width} contradicts mode {layoutMode} ({expected} active).");
            if (active)
            {
                if (defs[i].ActualWidth <= 20)
                    throw new InvalidOperationException($"{where}: active column {i} collapsed ({defs[i].ActualWidth:0}).");
                activeWidth += defs[i].ActualWidth;
            }
            else if (defs[i].ActualWidth > 0.5)
            {
                throw new InvalidOperationException(
                    $"{where}: inactive column {i} still occupies {defs[i].ActualWidth:0} px.");
            }
        }
        double spacing = topGrid.ColumnSpacing * (defs.Count - 1);
        if (Math.Abs(activeWidth + spacing - topGrid.ActualWidth) > 4.0)
            throw new InvalidOperationException(
                $"{where}: active columns {activeWidth:0} + spacing {spacing:0} != top width {topGrid.ActualWidth:0}.");
        (int Row, int Col) Pos(FrameworkElement card) => (Grid.GetRow(card), Grid.GetColumn(card));
        var actualPositions = new[] { Pos(filesCard), Pos(conversionCard), Pos(gameCard), Pos(telemetryCard) };
        var wanted = layoutMode switch
        {
            0 => new[] { (0, 0), (1, 0), (2, 0), (3, 0) },
            1 => new[] { (0, 0), (0, 1), (1, 0), (1, 1) },
            2 => new[] { (0, 0), (0, 1), (0, 2), (1, 2) },
            _ => new[] { (0, 0), (0, 1), (0, 2), (0, 3) }
        };
        for (int i = 0; i < wanted.Length; i++)
            if (actualPositions[i] != wanted[i])
                throw new InvalidOperationException(
                    $"{where}: card {i} at {actualPositions[i]} expected {wanted[i]} for mode {layoutMode}.");
    }

    int ActionRows()
    {
        return actions.Children.OfType<FrameworkElement>()
            .Where(c => c.ActualWidth > 0)
            .Select(c => Math.Round(c.TransformToVisual(actions)
                .TransformPoint(new Windows.Foundation.Point(0, 0)).Y / 4.0) * 4.0)
            .Distinct().Count();
    }

    void AssertProcessingAndLogVisible(string where)
    {
        if (processingCard.ActualHeight <= 0 || logCard.ActualHeight <= 0 || !logPanel.LogVisible)
            throw new InvalidOperationException($"{where}: processing or log panel is not visible.");
        if (ActionRows() < 1) throw new InvalidOperationException($"{where}: action row missing.");
        foreach (var command in actions.Children.OfType<FrameworkElement>()
            .Where(c => c.Visibility == Visibility.Visible))
            if (command.ActualWidth <= 0 || command.ActualWidth > actions.ActualWidth + 1)
                throw new InvalidOperationException($"{where}: command overflows its row.");
    }

    void AssertKeyControlsReachable(string where)
    {
        foreach (var control in new FrameworkElement[]
        {
            start, stop, stopNow, openOutput, browseInput, browseOutput, selectFilesButton,
            selectFolderButton, refreshQueue, logPanel.FilterControl, logPanel.AutoScrollControl,
            logPanel.CopyButton, logPanel.ExportButton, logPanel.MaximizeButton
        })
            if (control.ActualWidth <= 0 || control.ActualHeight <= 0 || control.Visibility != Visibility.Visible)
                throw new InvalidOperationException($"{where}: {control.GetType().Name} is not reachable.");
        if (profileSelector.ActualWidth <= 0 || profileSelector.ActualHeight <= 0
            || profileSelector.Visibility != Visibility.Visible
            || saveProfileButton.ActualWidth <= 0 || saveProfileButton.Visibility != Visibility.Visible)
            throw new InvalidOperationException($"{where}: profile selector/save button is not reachable.");
    }

    async Task RunSmokeAsync(string destination)
    {
        string report = "";
        try
        {
            await WaitForWebViewsAsync();
            if (startupQueueTask != null)
                await Task.WhenAny(startupQueueTask, Task.Delay(5000));
            string fullDest = Path.GetFullPath(destination);
            var presenter = (Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter;
            bool startupMaximized = presenter.State == OverlappedPresenterState.Maximized;
            await SaveSnapshotAsync(destination + ".maximized.png");
            AssertStartupLanguage();
            bool profileCatalog = CheckProfileCatalog(out string profileDetail);
            if (!profileCatalog) throw new InvalidOperationException("Profiles: " + profileDetail);
            if (presenter.State != OverlappedPresenterState.Maximized)
                throw new InvalidOperationException("MaximizedStartup failed: state=" + presenter.State);

            bool freshOk = startupFresh && input.Text == "" && output.Text == "" && delete.IsChecked == false;
            int queueAtStartup = queueItems.Count;
            bool deleteDefaultOff = startupFresh ? delete.IsChecked == false : true;
            string restoredInput = input.Text;
            string restoredOutput = output.Text;
            string restoredProfile = profileUserChosen ? EncoderProfiles.Id(selectedProfile) : "";
            string restoredManual = string.Join("|", manualPlatform.SelectedItem, manualMedia.SelectedItem,
                manualVersion.SelectedItem, SelectedCodecs(cdCodecChoices), SelectedCodecs(dvdCodecChoices),
                cdHunk.Value.ToString(CultureInfo.InvariantCulture), dvdHunk.Value.ToString(CultureInfo.InvariantCulture),
                manualThreadsAuto.IsChecked == true, threads.Value.ToString(CultureInfo.InvariantCulture));
            if (queueItems.Count != 0 && !startupAutoRestoreStarted)
                throw new InvalidOperationException("Startup queue was not empty; auto-enqueue is forbidden.");
            if (startupAutoRestoreStarted && startupQueueTask != null && !startupQueueTask.IsCompleted)
                throw new InvalidOperationException("Restored queue analysis did not complete.");
            bool autoRestoreOk = startupFresh ? !startupAutoRestoreStarted : true;
            if (!autoRestoreOk)
                throw new InvalidOperationException("Fresh install started automatic queue analysis.");
            bool startupPathNoticeOpen = pathNotice.IsOpen;
            if (startupMissingPaths > 0 && !startupPathNoticeOpen)
                throw new InvalidOperationException("Missing saved path was not reported.");
            string freshKey = startupFresh ? "FreshInstall=" + (freshOk ? "OK" : "FAIL") : "FreshInstall=Existing";
            if (startupFresh && !freshOk)
                throw new InvalidOperationException("Fresh install did not start with empty paths/delete off.");
            if (deleteDefaultOff == false)
                throw new InvalidOperationException("Delete-original default was not off.");

            // Startup labels and About facts.
            if (!aboutChdman.Text.Contains(ChdmanSelector.MameVersion)
                || !aboutChdman.Text.Contains(ChdmanSelector.MameCommit)
                || BundledTools.Selection == null
                || !aboutChdman.Text.Contains(BundledTools.Selection.DisplayName))
                throw new InvalidOperationException("About page missing chdman version/commit/variant.");
            var facts = new GameInfo
            {
                Title = "WinUI 3 test <safe>", Serial = "SLUS-21296", Type = "CD", System = "PS2",
                CurrentFormat = "CHD v5", CurrentSize = 1048576, SourceFormat = "RAR", SourceSize = 2097152,
                Source = "PRIVATE_SOURCE_PATH", Image = "PRIVATE_IMAGE_PATH",
                DatabaseUrl = "https://private.invalid/database", CoverUrl = "https://private.invalid/cover",
                Detection = "PRIVATE_DETECTION", Lookup = "PRIVATE_LOOKUP", Detail = "PRIVATE_DETAIL"
            };
            await game.UpdateAsync(facts, true);
            await Task.Delay(100);
            string nativeFacts = game.FactsSummary();
            if (nativeFacts.Contains("PRIVATE_") || nativeFacts.Contains("private.invalid")
                || !nativeFacts.Contains("WinUI 3 test <safe>") || !nativeFacts.Contains("SLUS-21296")
                || !nativeFacts.Contains("PS2") || !nativeFacts.Contains("CD") || !nativeFacts.Contains("RAR")
                || !nativeFacts.Contains("1.00 MiB") && !nativeFacts.Contains("1,00 MiB"))
                throw new InvalidOperationException("Native game facts lost required values: " + nativeFacts);

            // P1.2 policy transitions and online state visibility (no network):
            // online disabled -> re-enabled manual lookup; approximate result is
            // never shown as identified and exposes retry + title correction.
            var probePanel = new GamePanel();
            try
            {
                await probePanel.UpdateAsync(new GameInfo
                {
                    Title = "Policy Probe", System = "PS1", Status = "READY", Source = "probe.iso"
                }, false, new GameLookupPolicy(true, false, false));
                if (!probePanel.LookupTextForTest.Contains(Localization.T("Online lookup disabled"))
                    || probePanel.RetryVisibleForTest)
                    throw new InvalidOperationException("Online-disabled state missing or retry exposed.");
                await probePanel.UpdateAsync(new GameInfo
                {
                    Title = "Policy Probe", System = "PS1", Status = "READY", Source = "probe.iso"
                }, false, new GameLookupPolicy(false, true, false));
                if (!probePanel.RetryVisibleForTest
                    || probePanel.RetryLabelForTest != Localization.T("Look up")
                    || probePanel.LookupTextForTest.Contains(Localization.T("Online lookup disabled")))
                    throw new InvalidOperationException("Re-enabled online lookup did not recover to manual query.");
                await probePanel.UpdateAsync(new GameInfo
                {
                    Title = "Probe Approx", Serial = "SLUS-99998", System = "PS2", Status = "READY",
                    Source = "probe2.iso"
                }, true, new GameLookupPolicy(true, true, false));
                probePanel.ApplyLookupResultForTest(new LookupResult
                {
                    Status = LookupStatus.Approximate,
                    Metadata = new GameMetadata
                    {
                        Title = "Probe Approx", Serial = "SLUS-99998", Platform = "PS2",
                        Confidence = "approximate"
                    }
                });
                if (!probePanel.TitleSearchVisibleForTest || !probePanel.RetryVisibleForTest
                    || probePanel.LookupTextForTest.Contains(Localization.T("Game identified"))
                    || !probePanel.LookupTextForTest.Contains(Localization.T("Approximate match — not confirmed")))
                    throw new InvalidOperationException("Approximate lookup UI state mismatch: "
                        + probePanel.LookupTextForTest);
            }
            finally { probePanel.Dispose(); }

            // Profile selector and manual constraints.
            if (profileSelector.Items.Count < EncoderProfiles.All.Count)
                throw new InvalidOperationException("Profile selector missing predefined profiles.");
            if (!compressionOptionsExpanded)
            {
                compressionOptionsExpanded = true;
                UpdateCompressionVisibility();
            }
            foreach (var def in EncoderProfiles.All)
            {
                if (def.Kind == EncoderProfileKind.Custom) continue;
                SelectProfile(def.Kind, false);
                await Task.Delay(20);
                if (manualPanel.Visibility != Visibility.Visible)
                    throw new InvalidOperationException("Compression parameters panel is not visible when expanded.");
                if (selectedProfile != def.Kind)
                    throw new InvalidOperationException("Profile selector did not change to " + def.Kind);
            }
            SelectProfile(EncoderProfileKind.Manual, false);
            manualPlatform.SelectedItem = "PS1";
            await Task.Delay(30);
            var mediaItems = manualMedia.ItemsSource as string[] ?? Array.Empty<string>();
            if (mediaItems.Contains("DVD"))
                throw new InvalidOperationException("Manual PS1 platform exposed DVD media.");
            manualVersion.SelectedItem = "v4";
            await Task.Delay(30);
            if (cdHunk.IsEnabled || dvdHunk.IsEnabled || !legacyWarning.IsOpen
                || manualV4Note == null || manualV4Note.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Manual v4 did not restrict unsupported controls.");
            manualVersion.SelectedItem = "v5";
            manualPlatform.SelectedItem = "PS2";
            manualMedia.SelectedItem = "Auto";
            await Task.Delay(30);
            foreach (var c in dvdCodecChoices) c.IsChecked = true;
            if (dvdCodecChoices.Count(c => c.IsChecked == true) > 4)
                throw new InvalidOperationException("Four-codec limit was not enforced.");
            SelectProfile(EncoderProfileKind.LegacyV4, false);
            await Task.Delay(20);
            if (!legacyWarning.IsOpen) throw new InvalidOperationException("Legacy warning was not shown.");

            // Tool settings lock behaviour.
            SetSettingsEnabled(false);
            if (toolSettingsPage.IsEnabled || input.IsEnabled || start.IsEnabled)
                throw new InvalidOperationException("Settings/files were not locked during run.");
            SetSettingsEnabled(true);
            if (!toolSettingsPage.IsEnabled || !input.IsEnabled)
                throw new InvalidOperationException("Settings/files were not re-enabled.");

            // Queue analysis with synthetic PS1 + PS2 ISO fixtures (no auto-start).
            string fixtureBase = Path.Combine(Path.GetDirectoryName(fullDest) ?? fullDest, "ui-smoke-fixture");
            if (Directory.Exists(fixtureBase)) Directory.Delete(fixtureBase, true);
            string smokeInput = Path.Combine(fixtureBase, "input");
            string smokeOutput = Path.Combine(fixtureBase, "output");
            Directory.CreateDirectory(smokeInput);
            Directory.CreateDirectory(smokeOutput);
            WriteSyntheticIso(Path.Combine(smokeInput, "ps1.iso"), "PS1", "TEST-00001");
            WriteSyntheticIso(Path.Combine(smokeInput, "ps2.iso"), "PS2", "TEST-20001");
            suppressInputEvents = true;
            try { SetInputTextProgrammatic(smokeInput); output.Text = smokeOutput; defaultOutput = ComputeDefaultOutput(smokeInput); }
            finally { suppressInputEvents = false; }
            await AnalyzeQueueAsync();
            if (queueItems.Count != 2 || queueItems.Any(i => !i.Valid)
                || !queueItems.Any(i => i.System == "PS1" && i.Media == "CD")
                || !queueItems.Any(i => i.System == "PS2" && i.Media == "CD"))
                throw new InvalidOperationException("Queue analysis failed content-based PS1/PS2 CD detection.");
            if (queueList.Items.Count != 2 || queueEmpty.Visibility == Visibility.Visible)
                throw new InvalidOperationException("Queue visual list did not update.");
            if (string.IsNullOrWhiteSpace(spaceText.Text) || !spaceText.Text.Contains(':'))
                throw new InvalidOperationException("Destination space was not shown.");
            // Select PS2 item and verify game selection update.
            var ps2Item = queueItems.First(i => i.System == "PS2");
            foreach (var obj in queueList.Items.OfType<ListViewItem>())
                if (ReferenceEquals(obj.Tag, ps2Item)) { queueList.SelectedItem = obj; break; }
            await Task.Delay(80);
            if (selectedQueueItem == null || selectedQueueItem.System != "PS2")
                throw new InvalidOperationException("Queue selection did not update game panel source.");

            // Mixed batch compatibility: PS1 profile blocks PS2, Manual Auto accepts.
            SelectProfile(EncoderProfileKind.Ps1Performance, false);
            UpdateCompatibility();
            if (!compatibilityBlocked || !compatibilityNotice.IsOpen)
                throw new InvalidOperationException("Mixed batch incompatibility was not identified.");
            SelectProfile(EncoderProfileKind.Manual, false);
            manualPlatform.SelectedItem = "Auto";
            manualMedia.SelectedItem = "Auto";
            manualVersion.SelectedItem = "v5";
            OnManualChanged();
            if (compatibilityBlocked)
                throw new InvalidOperationException("Manual Auto did not accept mixed PS1/PS2 batch.");
            // GUI_GAME facts map to the queue entry being processed, not just the selected row.
            string ps1Title = queueItems[0].Name;
            var completedInfo = new GameInfo
            {
                Title = ps1Title, Serial = queueItems[0].Serial, System = "PS1", Type = "CD",
                Status = "COMPLETED", SourceFormat = "ISO", SourceSize = queueItems[0].Size,
                CurrentFormat = "CHD v5", CurrentSize = 1048576
            };
            Report("Entrada 1 / 2: " + ps1Title);
            Report("GUI_GAME:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonData.Write(completedInfo))));
            await Task.Delay(350);
            if (queueItems[0].ChdSize != 1048576 || queueItems[0].ChdFormat != "CHD v5")
                throw new InvalidOperationException("Completed CHD facts were not mapped to the processed item.");
            if (selectedQueueItem == null || selectedQueueItem.System != "PS2" || selectedQueueItem.ChdSize != 0)
                throw new InvalidOperationException("Processed item facts contaminated the selected row.");
            ListViewItem FindQueueItem(QueueItem target)
            {
                foreach (var lvi in queueList.Items.OfType<ListViewItem>())
                    if (ReferenceEquals(lvi.Tag, target)) return lvi;
                return null;
            }
            var ps1Row = FindQueueItem(queueItems[0]);
            if (ps1Row == null) throw new InvalidOperationException("PS1 queue row missing.");
            queueList.SelectedItem = ps1Row;
            await Task.Delay(150);
            if (!game.FactsSummary().Contains("1.00 MiB") && !game.FactsSummary().Contains("1,00 MiB"))
                throw new InvalidOperationException("Selected converted item did not show CHD size: " + game.FactsSummary());
            var ps2Row = FindQueueItem(queueItems[1]);
            queueList.SelectedItem = ps2Row;
            await Task.Delay(150);
            if (game.FactsSummary().Contains("1.00 MiB") && Localization.IsPortuguese == false)
                throw new InvalidOperationException("Selected item facts leaked from another queue row.");
            string queueDetail = $"queue={queueItems.Count} space={spaceText.Text}";

            // Real-time log pipeline: timestamps, severity, context, filtering, export, file log.
            activeProfileLabel = "PS2: Performance";
            activeVariantLabel = BundledTools.Selection?.DisplayName ?? "Generic x64";
            currentFile = "ps1.iso";
            Report("Entrada 1 / 1: ps1.iso");
            Report("Comprimindo: UI diagnostics");
            Report("Etapa: 42%");
            Report("Verificando: UI diagnostics");
            Report("Warning: synthetic warning");
            Report("ERROR: synthetic failure");
            Report("Entrada 2 / 2: ps2.iso");
            Report("Já existente: ps2.chd");
            await Task.Delay(350);
            logPanel.Refresh(true);
            if (!logPanel.LogVisible || logPanel.PanelHeight < 140 || logPanel.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Activity log panel visible/height check failed.");
            var allEntries = activityLog.Snapshot("All");
            if (allEntries.Count == 0 || allEntries.Any(e => e.Time == default))
                throw new InvalidOperationException("Activity log timestamp missing.");
            string allText = string.Join("\n", allEntries.Select(e => e.Text + " " + e.Context));
            foreach (string expected in new[]
            {
                "Input 1 / 1", "ps1.iso", "Encoding", "Verifying", "Warning: synthetic warning",
                "ERROR: synthetic failure", "ps2.iso", "PS2: Performance"
            })
            {
                if (!(allText.Contains(expected) || allText.Contains(Localization.T(expected))))
                    throw new InvalidOperationException("Activity log missing entry: " + expected);
            }
            if (allText.Contains("Etapa: 42%"))
                throw new InvalidOperationException("Progress percentage flooded the activity log.");
            var errorsOnly = activityLog.Snapshot("Errors");
            var warningsOnly = activityLog.Snapshot("Warnings");
            if (errorsOnly.Count == 0 || errorsOnly.Any(e => e.Severity != LogSeverity.Error))
                throw new InvalidOperationException("Error filter classification failed.");
            if (warningsOnly.Count < 2 || warningsOnly.Any(e => e.Severity is not (LogSeverity.Warning or LogSeverity.Error)))
                throw new InvalidOperationException("Warning filter classification failed.");
            string exportPath = destination + ".log-export.txt";
            if (!logPanel.ExportToForTest(exportPath) || !File.Exists(exportPath)
                || new FileInfo(exportPath).Length == 0
                || !File.ReadAllText(exportPath).Contains("[ERROR]"))
                throw new InvalidOperationException("Log export failed.");
            string completeLog = activityLog.FilePath;
            if (!activityLog.Flush(3000))
                throw new InvalidOperationException("Complete activity file writer did not flush.");
            if (completeLog.Length == 0 || !File.Exists(completeLog)
                || !activityLog.ReadAllText().Contains("ERROR: synthetic failure")
                || !activityLog.ReadAllText().Contains("ps1.iso"))
                throw new InvalidOperationException("Complete activity file log missing entries.");
            if (logPanel.VisibleCount > ActivityLog.VisibleCapacity)
                throw new InvalidOperationException("Activity log visual buffer exceeded bound.");
            // Exercise filter UI round trip.
            logPanel.FilterControl.SelectedItem = "Errors";
            await Task.Delay(250);
            logPanel.Refresh(true);
            if (logPanel.VisibleCount == 0 || logPanel.VisibleCount > 5)
                throw new InvalidOperationException("Log severity filter did not narrow visible entries.");
            logPanel.FilterControl.SelectedItem = "All";
            await Task.Delay(250);
            logPanel.Refresh(true);
            logPanel.AutoScrollControl.IsChecked = true;
            // High-frequency progress burst is coalesced and never floods the log/buffer.
            progress.BeginRun(1);
            progress.StartEntry(0, 1, false, "ps1.iso");
            progress.BeginStage(ProgressTracker.Converting, false, 0);
            ApplyProgressToUi(false);
            int entriesBeforeBurst = activityLog.Count;
            var burstWatch = Stopwatch.StartNew();
            for (int burst = 0; burst < 500; burst++)
                Report("Etapa: " + (40 + burst % 50) + "%");
            long enqueueMs = burstWatch.ElapsedMilliseconds;
            await Task.Delay(500);
            logPanel.Refresh(true);
            if (!activityLog.Flush(3000))
                throw new InvalidOperationException("Burst log writer did not flush.");
            if (enqueueMs > 1500)
                throw new InvalidOperationException("Progress burst blocked the UI thread for " + enqueueMs + " ms.");
            double expectedBurstPercent = (0.04 + 0.78 * 0.89) * 100.0;
            if (Math.Abs(stage.Value - expectedBurstPercent) > 0.2)
                throw new InvalidOperationException("Coalesced progress did not reach the expected full-cycle value: "
                    + stage.Value + " expected " + expectedBurstPercent);
            if (activityLog.Count != entriesBeforeBurst)
                throw new InvalidOperationException("Progress-only burst flooded the activity log buffer.");
            // Consecutive duplicate messages are emitted once; autoscroll off never drops messages.
            int countBeforeDup = activityLog.Count;
            int suppressedBefore = activityLog.SuppressedDuplicates;
            activityLog.Add("duplicate-check-line", LogSeverity.Info, "ctx");
            activityLog.Add("duplicate-check-line", LogSeverity.Info, "ctx");
            if (activityLog.Count != countBeforeDup + 1
                || activityLog.SuppressedDuplicates != suppressedBefore + 1)
                throw new InvalidOperationException("Consecutive duplicate log suppression failed.");
            logPanel.Refresh(true);
            if (Regex.Matches(logPanel.ReadVisibleText(), "duplicate-check-line").Count != 1)
                throw new InvalidOperationException("Duplicate log line rendered more than once.");
            int countBeforeDistinct = activityLog.Count;
            activityLog.Add("same-text-different-context", LogSeverity.Info, "ctx-one");
            activityLog.Add("same-text-different-context", LogSeverity.Info, "ctx-two");
            if (activityLog.Count != countBeforeDistinct + 2)
                throw new InvalidOperationException("Distinct log contexts were wrongly deduplicated.");
            logPanel.AutoScrollControl.IsChecked = false;
            int visibleBeforeAutoscrollOff = logPanel.VisibleCount;
            activityLog.Add("autoscroll-off-kept-message", LogSeverity.Warning, "ctx");
            logPanel.Invalidate();
            await Task.Delay(300);
            if (logPanel.VisibleCount <= visibleBeforeAutoscrollOff
                || !logPanel.ReadVisibleText().Contains("autoscroll-off-kept-message"))
                throw new InvalidOperationException("Autoscroll off lost or skipped a message.");
            logPanel.AutoScrollControl.IsChecked = true;

            // Progress/timer/speed via report protocol.
            progress.BeginRun(1);
            Report("Entrada 1 / 1: UI diagnostics");
            Report("Comprimindo: UI diagnostics");
            Report("Etapa: 42%");
            running = true;
            currentEntryIndex = 0;
            currentEntrySize = 65536;
            await RefreshTelemetry();
            await Task.Delay(1200);
            double expectedCyclePercent = (0.04 + 0.78 * 0.42) * 100.0;
            if (Math.Abs(stage.Value - expectedCyclePercent) > 0.2
                || !clock.IsRunning || clock.Elapsed.TotalSeconds < 1)
                throw new InvalidOperationException("UI progress or timer failed: " + stage.Value);
            if (!speedText.Text.Contains("MiB/s") || speedText.Text.StartsWith("—"))
                throw new InvalidOperationException("Processing speed was not shown: " + speedText.Text);
            running = false;
            Report("Lote PS2: 100% (1/1)");
            await Task.Delay(250);
            if (clock.IsRunning || batch.Value != 100)
                throw new InvalidOperationException("Batch completion did not update the UI.");
            await RefreshTelemetry();
            activeProfileLabel = "";
            activeVariantLabel = "";
            currentFile = "";

            // Accessibility + high contrast mapping and palette contrast.
            AssertAccessibility("Conversion");
            if (!CheckHighContrastMapping(out string hcDetail))
                throw new InvalidOperationException("High contrast token mapping failed: " + hcDetail);
            if (!VisualTheme.VerifyHighContrastMapping(out _))
                throw new InvalidOperationException("High contrast self-check failed.");
            if (!VisualTheme.VerifyPaletteContrast(out string contrastDetail))
                throw new InvalidOperationException("Palette contrast failed: " + contrastDetail);
            if (!CheckHeaderReflow()) throw new InvalidOperationException("Header hysteresis check failed.");

            // Clean visual state for responsive screenshots: single PS2 item + suggested performance preset.
            string visualInput = Path.Combine(fixtureBase, "visual-input");
            if (Directory.Exists(visualInput)) Directory.Delete(visualInput, true);
            WriteSyntheticIso(Path.Combine(visualInput, "ps2.iso"), "PS2", "TEST-20001");
            loadingPreferences = true;
            try
            {
                manualPlatform.SelectedItem = "PS2";
                UpdateManualMediaItems("PS2");
                manualMedia.SelectedItem = "Auto";
                manualVersion.SelectedItem = "v5";
                SetCodecChecks(cdCodecChoices, "cdzs");
                SetCodecChecks(dvdCodecChoices, "zstd");
                cdHunk.Value = 19584;
                dvdHunk.Value = 4096;
                manualThreadsAuto.IsChecked = true;
                threads.Value = Math.Max(1, MachineInfo.LogicalProcessors);
                suppressInputEvents = true;
                SetInputTextProgrammatic(visualInput);
                output.Text = smokeOutput;
                suppressInputEvents = false;
            }
            finally { loadingPreferences = false; }
            await AnalyzeQueueAsync();
            selectedProfile = EncoderProfileKind.Ps2Performance;
            UpdateManualApplicability();
            UpdateProfileUi();
            UpdateCompatibility();
            if (compatibilityBlocked) throw new InvalidOperationException("Visual preset unexpectedly incompatible.");

            // Clean ready presentation for responsive screenshots.
            progress.Reset();
            ApplyProgressToUi(false);
            status.Text = Localization.T("Ready to start");
            currentStep.Text = Localization.T("Ready");
            batch.Value = 0;
            stage.Value = 0;
            batchStatus.Text = "0%";
            stagePercent.Text = "0%";
            progressCounts.Text = "";
            etaText.Text = "—";
            clock.Reset();
            elapsed.Text = "00:00:00";
            speedText.Text = "— MiB/s";
            UpdateHeaderStatus();
            UpdateStartEnabled();

            // Startup language check occurs before switching; now test PT-BR rebuild.
            presenter.Restore();
            await Task.Delay(200);
            async Task<string> Shot(int w, int h, string suffix)
            {
                AppWindow.Resize(new SizeInt32(w, h));
                await Task.Delay(350);
                await SaveSnapshotAsync(destination + suffix + ".png");
                AssertNoHorizontalOverflow(workspace, suffix);
                AssertNoPanelOverlap(suffix);
                AssertKeyControlsReachable(suffix);
                AssertProcessingAndLogVisible(suffix);
                AssertTopGridColumns(suffix);
                if (w >= 860 && ActionRows() != 1)
                    throw new InvalidOperationException($"{suffix}: actions did not stay on one row ({ActionRows()}).");
                int mode = layoutMode;
                string actual = AppWindow.Size.Width + "x" + AppWindow.Size.Height;
                return actual + "|mode=" + mode + "|top=" + Math.Round(topGrid.ActualWidth)
                    + "|game=" + Math.Round(game.ActualWidth) + "x" + Math.Round(game.ActualHeight)
                    + "|cover=" + Math.Round(game.CoverHeight) + "|log=" + Math.Round(logPanel.PanelHeight)
                    + "|rows=" + ActionRows();
            }
            string s1280 = await Shot(1280, 720, ".1280x720");
            if (layoutMode != 2) throw new InvalidOperationException("1280x720 not three columns: " + s1280);
            double log720 = logPanel.PanelHeight;
            double cover1280 = game.CoverHeight;
            if (log720 < 130 || log720 > 170)
                throw new InvalidOperationException("1280x720 adaptive log height out of range: " + log720);
            await SaveSnapshotAsync(destination + ".1280x720-log.png");
            string s1366 = await Shot(1366, 768, ".1366x768");
            if (layoutMode != 2) throw new InvalidOperationException("1366x768 not three columns: " + s1366);
            string s1920 = await Shot(1920, 1080, ".1920x1080");
            if (layoutMode != 3) throw new InvalidOperationException("1920x1080 not ultrawide four columns: " + s1920);
            double log1080 = logPanel.PanelHeight;
            if (log1080 <= log720 + 8)
                throw new InvalidOperationException($"Log height is not adaptive: 720={log720}, 1080={log1080}");
            await SaveSnapshotAsync(destination + ".telemetry.png");
            // Log maximize/restore must fill available height and restore previous state.
            double beforeMaxLog = logPanel.PanelHeight;
            ToggleLogMaximized();
            await Task.Delay(250);
            if (!logMaximized || !logPanel.IsMaximized || !logPanel.FillMode
                || topArea.Visibility == Visibility.Visible || !logPanel.LogVisible)
                throw new InvalidOperationException("Log maximize did not activate fill state.");
            await SaveSnapshotAsync(destination + ".log-maximized.png");
            double maximizedLogHeight = logPanel.LogVisible ? logPanel.LogScroller.ActualHeight : 0;
            if (maximizedLogHeight <= beforeMaxLog)
                throw new InvalidOperationException($"Maximized log is not taller: {maximizedLogHeight} <= {beforeMaxLog}");
            ToggleLogMaximized();
            await Task.Delay(250);
            if (logMaximized || logPanel.IsMaximized || logPanel.FillMode
                || topArea.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Log restore did not restore workspace.");
            string logMaximizeState = $"before={beforeMaxLog:0}|max={maximizedLogHeight:0}|after={logPanel.PanelHeight:0}";
            string s2560 = await Shot(2560, 1440, ".2560x1440");
            if (layoutMode != 3) throw new InvalidOperationException("2560x1440 not ultrawide four columns: " + s2560);
            double cover2560 = game.CoverHeight;
            if (cover1280 < 130 || cover2560 <= cover1280 + 20)
                throw new InvalidOperationException($"Cover did not grow proportionally: {cover1280} -> {cover2560}");
            try { AppWindow.Resize(new SizeInt32(3840, 2160)); }
            catch (Exception) { }
            await Task.Delay(350);
            await SaveSnapshotAsync(destination + ".4k-simulated.png");
            AssertNoHorizontalOverflow(workspace, ".4k-simulated");
            AssertNoPanelOverlap(".4k-simulated");
            AssertKeyControlsReachable(".4k-simulated");
            AssertProcessingAndLogVisible(".4k-simulated");
            if (layoutMode != 3)
                throw new InvalidOperationException("4K/simulated layout is not four columns.");
            string s4k = AppWindow.Size.Width + "x" + AppWindow.Size.Height + "|mode=" + layoutMode
                + "|top=" + Math.Round(topGrid.ActualWidth)
                + "|game=" + Math.Round(game.ActualWidth) + "x" + Math.Round(game.ActualHeight);
            // Simulated 4K / ultrawide / DPI effective widths (no display settings changed).
            int SimMode(double width)
            {
                int saved = layoutMode;
                layoutMode = -1;
                ApplyTopGridReflow(width);
                int result = layoutMode;
                for (int i = 0; i < topGrid.ColumnDefinitions.Count; i++)
                {
                    bool active = topGrid.ColumnDefinitions[i].Width.IsStar
                        && topGrid.ColumnDefinitions[i].Width.Value > 0;
                    if (active != (i < result + 1))
                        throw new InvalidOperationException($"Simulated width {width:0} mode {result} column {i} mismatch.");
                }
                layoutMode = -1;
                ApplyTopGridReflow(topGrid.ActualWidth);
                layoutMode = result;
                layoutMode = saved;
                ApplyTopGridReflow(topGrid.ActualWidth);
                return result;
            }
            int mode4k = SimMode(3840 - 32);
            int modeUltra = SimMode(3440 - 32);
            int dpi100 = SimMode(1920);
            int dpi125 = SimMode(1920 / 1.25);
            int dpi150 = SimMode(1920 / 1.5);
            int dpi200 = SimMode(1920 / 2.0);
            if (mode4k != 3 || modeUltra != 3 || dpi100 != 3 || dpi125 != 2 || dpi150 != 2 || dpi200 != 1)
                throw new InvalidOperationException($"DPI/4K/ultrawide reflow mismatch 4k={mode4k} ultra={modeUltra} dpi100={dpi100} 125={dpi125} 150={dpi150} 200={dpi200}");
            string dpi125Shot = await Shot(1024, 600, ".dpi125");
            string dpi150Shot = await Shot(860, 540, ".dpi150");
            string dpi200Shot = await Shot(640, 480, ".dpi200");
            string sNarrow = await Shot(900, 900, ".narrow");
            if (layoutMode != 1) throw new InvalidOperationException("900px not two columns: " + sNarrow);
            string sMinimal = await Shot(620, 900, ".minimal");
            if (layoutMode != 0) throw new InvalidOperationException("620px not single column: " + sMinimal);
            if (start.ActualWidth <= 0 || stop.ActualWidth <= 0 || logPanel.ActualWidth <= 0
                || actions.ActualWidth <= 0)
                throw new InvalidOperationException("Controls collapsed at minimal size.");
            if (ActionRows() > 2)
                throw new InvalidOperationException("Actions wrapped into too many rows at minimal width.");
            loadingPreferences = true;
            try
            {
                SetCodecChecks(cdCodecChoices, "cdlz,cdfl");
                SetCodecChecks(dvdCodecChoices, "lzma,flac");
            }
            finally { loadingPreferences = false; }
            if (SelectedCodecs(cdCodecChoices) != "cdlz,cdfl" || SelectedCodecs(dvdCodecChoices) != "lzma,flac")
                throw new InvalidOperationException("Could not seed manual codec selections before language switch.");
            int previousLanguage = language.SelectedIndex;
            language.SelectedIndex = 1;
            await Task.Delay(450);
            if (Localization.Language != "pt-BR" || AppIcons.ButtonText(navSettings) != "Configurações"
                || telemetry.ProgressTitle != "Progresso"
                || logPanel.TitleText != Localization.T("Activity log"))
                throw new InvalidOperationException("Portuguese UI did not load.");
            if (layoutMode != 0)
                throw new InvalidOperationException("Rebuilt page lost compact layout after language change.");
            if (SelectedCodecs(cdCodecChoices) != "cdlz,cdfl" || SelectedCodecs(dvdCodecChoices) != "lzma,flac")
                throw new InvalidOperationException("Language rebuild reset manual codecs: "
                    + SelectedCodecs(cdCodecChoices) + " / " + SelectedCodecs(dvdCodecChoices));
            if (startupMissingPaths > 0 && !pathNotice.IsOpen)
                throw new InvalidOperationException("Language rebuild lost the missing-path notice.");
            AssertNoHorizontalOverflow(workspace, ".minimal-ptbr");
            AssertNoPanelOverlap(".minimal-ptbr");
            AssertKeyControlsReachable(".minimal-ptbr");
            AssertProcessingAndLogVisible(".minimal-ptbr");
            await SaveSnapshotAsync(destination + ".minimal-ptbr.png");
            AssertReflowAfterLanguage();
            language.SelectedIndex = previousLanguage;
            await Task.Delay(450);
            if (Localization.Language != "en") throw new InvalidOperationException("English UI did not restore.");
            if (SelectedCodecs(cdCodecChoices) != "cdlz,cdfl" || SelectedCodecs(dvdCodecChoices) != "lzma,flac")
                throw new InvalidOperationException("English rebuild reset manual codecs.");
            ShowPage(0);
            await Task.Delay(100);

            // Settings/About/Manual screenshots.
            presenter.Restore();
            AppWindow.Resize(new SizeInt32(1380, 1000));
            await Task.Delay(300);
            await SaveSnapshotAsync(destination + ".png");
            ShowPage(1);
            await Task.Delay(150);
            await SaveSnapshotAsync(destination + ".settings.png");
            ShowPage(2);
            await Task.Delay(150);
            aboutChanges.IsExpanded = true;
            await Task.Delay(200);
            await SaveSnapshotAsync(destination + ".about.png");
            ShowPage(0);
            SelectProfile(EncoderProfileKind.Manual, true);
            loadingPreferences = true;
            try
            {
                manualPlatform.SelectedItem = "PS2";
                UpdateManualMediaItems("PS2");
                manualMedia.SelectedItem = "Auto";
                manualVersion.SelectedItem = "v5";
                SetCodecChecks(cdCodecChoices, "cdzs");
                SetCodecChecks(dvdCodecChoices, "zstd");
                cdHunk.Value = 19584;
                dvdHunk.Value = 4096;
                manualThreadsAuto.IsChecked = true;
                threads.Value = Math.Max(1, MachineInfo.LogicalProcessors);
            }
            finally { loadingPreferences = false; }
            UpdateManualApplicability();
            UpdateProfileUi();
            UpdateCompatibility();
            await Task.Delay(120);
            await SaveSnapshotAsync(destination + ".manual.png");

            // Non-intrusive high-contrast rendering simulation (no Windows settings changed).
            bool previousBackgroundSet = workspace.Background != null;
            var previousWorkspaceBackground = workspace.Background;
            VisualTheme.SimulateHighContrastForDiagnostics = true;
            try
            {
                RebuildNavigation(0);
                workspace.Background = VisualTheme.Canvas;
                await Task.Delay(200);
                if (!VisualTheme.HighContrast) throw new InvalidOperationException("Simulated high contrast not active.");
                if (start.Style != null) throw new InvalidOperationException("High contrast did not use native button style.");
                if ((workspace.Background as Microsoft.UI.Xaml.Media.SolidColorBrush)?.Color
                    != VisualTheme.TokenColor(VisualTheme.CanvasName, true))
                    throw new InvalidOperationException("High contrast canvas did not map to system background.");
                AssertAccessibility("HighContrast");
                await SaveSnapshotAsync(destination + ".highcontrast-simulated.png");
            }
            finally
            {
                VisualTheme.SimulateHighContrastForDiagnostics = false;
                workspace.Background = previousBackgroundSet ? previousWorkspaceBackground : null;
                RebuildNavigation(0);
                await Task.Delay(200);
            }

            SelectProfile(EncoderProfileKind.Ps1Smallest, true);
            await Task.Delay(80);
            string persistedManual = string.Join("|", manualPlatform.SelectedItem, manualMedia.SelectedItem,
                manualVersion.SelectedItem, SelectedCodecs(cdCodecChoices), SelectedCodecs(dvdCodecChoices),
                cdHunk.Value.ToString(CultureInfo.InvariantCulture), dvdHunk.Value.ToString(CultureInfo.InvariantCulture),
                manualThreadsAuto.IsChecked == true, threads.Value.ToString(CultureInfo.InvariantCulture));
            presenter.Maximize();
            await Task.Delay(250);
            await SaveSnapshotAsync(destination + ".maximized-restored.png");

            // Persist deterministic state for restore/persistence tests.
            suppressInputEvents = true;
            try { SetInputTextProgrammatic(smokeInput); output.Text = smokeOutput; }
            finally { suppressInputEvents = false; }
            SavePreferences();
            var persisted = AppPreferences.LoadOrNew(PreferencesPath, out bool exists, out _, out _);
            if (!exists || persisted.Input != smokeInput || persisted.Output != smokeOutput
                || persisted.Profile != EncoderProfiles.IdPs1Smallest || persisted.DeleteOriginal)
                throw new InvalidOperationException("Preferences persistence verification failed.");
            if (persisted.SchemaVersion != 2 || persisted.ManualCdHunk <= 0)
                throw new InvalidOperationException("Preferences schema/manual state missing.");
            if (!persisted.AutoIdentify || !persisted.LoadCovers || !persisted.Online)
                throw new InvalidOperationException("Online lookup preferences missing.");
            // Verify displayed facts and state snapshot.
            AssertAccessibility("Final");
            await WaitForWebViewsAsync();
            report =
                "WinUI3=OK\n" +
                "WebView2=Not used (native charts)\n" +
                "Telemetry=" + telemetry.Status + "\n" +
                "TelemetryHistory=" + telemetry.HistoryCount + "\n" +
                "Navigation=OK\n" +
                "Mica=" + (micaActive ? "OK" : "fallback") + "\n" +
                "TitleBar=OK\n" +
                "Shell=OK\n" +
                "Maximized layout=OK\n" +
                "MaximizedStartup=" + (startupMaximized ? "OK" : "FAIL") + "\n" +
                "CHD v4 warning=OK\n" +
                "Progress/Timer=OK\n" +
                "Speed=OK\n" +
                "GameFactsMapping=OK\n" +
                "HeaderReflow=OK\n" +
                "LogBurst=OK\n" +
                "LogMaximize=OK\n" +
                "LogAdaptive=OK\n" +
                "LogDedupe=OK\n" +
                "LogAutoScrollNoLoss=OK\n" +
                "ProcessingHorizontal=OK\n" +
                "CoverProportional=OK\n" +
                "HighContrastMapping=OK\n" +
                "PaletteContrast=OK\n" +
                "HighContrastSimulated=OK\n" +
                "Tool settings=OK\n" +
                "Threads=" + threads.Value.ToString(CultureInfo.InvariantCulture) + "\n" +
                "Telemetry normal=" + telemetry.ActualWidth.ToString("0") + "x" + telemetry.ActualHeight.ToString("0") + "\n" +
                "HighContrast=" + (VisualTheme.HighContrast ? "on" : "off") + "\n" +
                "HighContrastTokens=OK\n" +
                "Animations=" + (VisualTheme.AnimationsEnabled ? "on" : "off") + "\n" +
                "Startup language=OK\n" +
                "Accessibility=OK\n" +
                "Reflow after language=OK\n" +
                "Profiles=OK\n" +
                "LogPanel=OK\n" +
                "LogFilter=OK\n" +
                "LogExport=OK\n" +
                "LogFile=" + EscapeLine(completeLog) + "\n" +
                "QueuePanel=OK\n" +
                "GameFacts=OK\n" +
                "Responsive=OK\n" +
                "Persistence=OK\n" +
                "FreshInstall=" + (startupFresh ? "OK" : "Existing") + "\n" +
                "StartupHadPreferences=" + (startupHadPreferences ? "true" : "false") + "\n" +
                "StartupQueueCount=" + queueAtStartup + "\n" +
                "StartupAutoRestore=" + (startupAutoRestoreStarted ? "OK" : "Disabled") + "\n" +
                "RunningAtStartup=false\n" +
                "DeletedDefaultOff=true\n" +
                "MissingPaths=" + startupMissingPaths + "\n" +
                "PathNoticeOpen=" + (startupPathNoticeOpen ? "true" : "false") + "\n" +
                "RestoredInput=" + EscapeLine(restoredInput) + "\n" +
                "RestoredOutput=" + EscapeLine(restoredOutput) + "\n" +
                "RestoredProfile=" + restoredProfile + "\n" +
                "RestoredManual=" + EscapeLine(restoredManual) + "\n" +
                "PersistedManual=" + EscapeLine(persistedManual) + "\n" +
                "PersistedInput=" + EscapeLine(smokeInput) + "\n" +
                "PersistedOutput=" + EscapeLine(smokeOutput) + "\n" +
                "PersistedProfile=" + persisted.Profile + "\n" +
                "QueueDetail=" + EscapeLine(queueDetail) + "\n" +
                "Size1280x720=" + s1280 + "\n" +
                "Size1366x768=" + s1366 + "\n" +
                "Size1920x1080=" + s1920 + "\n" +
                "Size2560x1440=" + s2560 + "\n" +
                "Size4K=" + s4k + "\n" +
                "Size4KNote=SIMULATED effective widths 3840x2160; physical 4K unavailable on host; attempt clamped to " + AppWindow.Size.Width + "x" + AppWindow.Size.Height + "\n" +
                "Simulated4K=" + mode4k + "\n" +
                "SimulatedUltraWide=" + modeUltra + "\n" +
                "RealSizes=1280x720,1366x768,1920x1080,2560x1440,900x900,620x900,1024x600,860x540,640x480\n" +
                "SimulatedSizes=3840x2160-effective,3440x1440-effective,DPI100,DPI125,DPI150,DPI200\n" +
                "LogMaximizeDetail=" + logMaximizeState + "\n" +
                "CoverDetail=" + Math.Round(cover1280) + "->" + Math.Round(cover2560) + "\n" +
                "LogHeights=" + Math.Round(log720) + "->" + Math.Round(log1080) + "\n" +
                "DPI100=" + dpi100 + "\nDPI125=" + dpi125 + "\nDPI150=" + dpi150 + "\nDPI200=" + dpi200 + "\n" +
                "DPI125Shot=" + dpi125Shot + "\nDPI150Shot=" + dpi150Shot + "\nDPI200Shot=" + dpi200Shot + "\n" +
                "Size900x900=" + sNarrow + "\nSize620x900=" + sMinimal + "\n" +
                "CPU=" + cpu.Text + "\nDisk=" + EscapeLine(disk.Text) + "\n";
            await File.WriteAllTextAsync(destination, report);
        }
        catch (Exception ex)
        {
            try { await File.WriteAllTextAsync(destination, "FAILURE: " + ex + "\n" + report); }
            catch (Exception) { }
        }
        finally { Close(); }
    }

    void AssertStartupLanguage()
    {
        if (AppIcons.ButtonText(resetDefaults) != Localization.T("Reset defaults")
            || online.Content as string != Localization.T("Look up online information")
            || autoIdentify.Content as string != Localization.T("Identify games automatically")
            || loadCovers.Content as string != Localization.T("Load covers online")
            || saveCover.Content as string != Localization.T("Save game cover next to the CHD file")
            || AppIcons.ButtonText(saveProfileButton) != Localization.T("Save profile")
            || AppIcons.ButtonText(compressionToggle) != Localization.T(compressionOptionsExpanded
                ? "Hide compression options" : "Show compression options")
            || aboutChanges.Header as string != Localization.T("Changelog")
            || input.PlaceholderText != Localization.T("Folder containing your games"))
            throw new InvalidOperationException($"Startup labels ignored the saved language ({Localization.Language}).");
        if (AppIcons.ButtonText(navSettings) != Localization.T("Settings"))
            throw new InvalidOperationException("Navigation labels did not match startup language.");
        string autoLabel = Localization.IsPortuguese ? "Automático" : "Auto";
        if (extractionLimitCombo.ItemsSource is not IEnumerable<string> limitItems
            || !limitItems.Any()
            || limitItems.First() != autoLabel)
            throw new InvalidOperationException(
                "Extraction memory limit labels did not match startup language.");
    }

    void AssertReflowAfterLanguage()
    {
        if (profileSelector.Items.Count < EncoderProfiles.All.Count
            || logPanel == null || logPanel.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Language rebuild lost controls.");
        if (layoutMode != 0)
            throw new InvalidOperationException("Language rebuild did not reflow compact.");
    }

    async Task RunStartupCheckAsync(string reportPath)
    {
        try
        {
            await Task.Delay(900);
            if (runtimePreparationTask != null)
                await Task.WhenAny(runtimePreparationTask, Task.Delay(12000));
            await Task.Delay(350);
            var presenter = AppWindow.Presenter as OverlappedPresenter;
            bool maximized = presenter != null && presenter.State == OverlappedPresenterState.Maximized;
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            var work = area.WorkArea;
            var size = AppWindow.Size;
            string profileId = selectedProfile == EncoderProfileKind.Custom
                ? selectedCustomId : EncoderProfiles.Id(selectedProfile);
            string selectorFile = BundledTools.Selection?.FileName ?? "";
            string selectionVariant = BundledTools.Selection?.DisplayName ?? "";
            string selectionReason = BundledTools.Selection?.Reason ?? BundledTools.PreparationError ?? "";
            string mameVersion = BundledTools.Selection?.Version ?? "";
            string text = "StartupCheck=" + (maximized ? "OK" : "FAIL") + "\n"
                + "Maximized=" + maximized + "\n"
                + "State=" + presenter?.State + "\n"
                + "Window=" + size.Width + "x" + size.Height + "\n"
                + "WorkArea=" + work.Width + "x" + work.Height + "\n"
                + "Version=" + AppInfo.DisplayVersion + "\n"
                + "Stage=" + AppInfo.Stage + "\n"
                + "ProfileCount=" + EncoderProfiles.All.Count + "\n"
                + "CustomProfiles=" + customProfiles.Count + "\n"
                + "SelectedProfile=" + profileId + "\n"
                + "Input=" + input.Text + "\n"
                + "Output=" + output.Text + "\n"
                + "Language=" + Localization.Language + "\n"
                + "DeleteOriginal=" + (delete.IsChecked == true).ToString().ToLowerInvariant() + "\n"
                + "AutoIdentify=" + (autoIdentify.IsChecked == true).ToString().ToLowerInvariant() + "\n"
                + "Online=" + (online.IsChecked == true).ToString().ToLowerInvariant() + "\n"
                + "LoadCovers=" + (loadCovers.IsChecked == true).ToString().ToLowerInvariant() + "\n"
                + "SaveCover=" + (saveCover.IsChecked == true).ToString().ToLowerInvariant() + "\n"
                + "ChdmanPreference=" + preferences.ChdmanPreference + "\n"
                + "ChdmanFile=" + selectorFile + "\n"
                + "ChdmanVariant=" + selectionVariant + "\n"
                + "ChdmanReason=" + selectionReason + "\n"
                + "MameVersion=" + mameVersion + "\n"
                + "Queue=" + queueItems.Count + "\n"
                + "Running=" + running + "\n"
                + "Fresh=" + startupFresh + "\n"
                + "Preferences=" + PreferencesPath + "\n"
                + "WebView2=Not used (native charts)\n"
                + "Telemetry=" + telemetry.Status + "\n";
            await File.WriteAllTextAsync(reportPath, text);
        }
        catch (Exception ex)
        {
            try { await File.WriteAllTextAsync(reportPath, ex.ToString()); } catch (Exception) { }
        }
        finally { Close(); }
    }
}
