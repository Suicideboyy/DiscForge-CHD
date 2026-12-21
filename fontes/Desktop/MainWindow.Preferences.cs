using Microsoft.UI.Xaml.Automation;
using Windows.Storage.Pickers;

sealed partial class MainWindow
{
    static string PreferencesPath => Path.Combine(AppPaths.UserData, "preferences.json");

    void LoadPreferences()
    {
        loadingPreferences = true;
        preferences = AppPreferences.LoadOrNew(PreferencesPath, out bool existed, out bool migrated, out string error);
        startupFresh = !existed;
        startupHadPreferences = existed;
        startupInput = preferences.Input ?? "";
        startupOutput = preferences.Output ?? "";
        startupProfile = preferences.Profile ?? "";
        startupMissingPaths = AppPreferences.MissingPaths(preferences).Count;
        Localization.SetLanguage(string.Equals(preferences.Language, "pt-BR", StringComparison.OrdinalIgnoreCase)
            ? "pt-BR" : "en");
        language.SelectedIndex = Localization.IsPortuguese ? 1 : 0;
        if (migrated)
            pendingPreferenceInfo = "Preferences migrated to schema 2.";
        if (!string.IsNullOrEmpty(error))
            pendingPreferenceError = "Preferences could not be read; defaults used: " + error;
        loadingPreferences = false;
    }

    void ApplyLoadedPreferences()
    {
        loadingPreferences = true;
        try
        {
            ApplyControlLabels();
            SetInputTextProgrammatic(preferences.Input ?? "");
            defaultOutput = ComputeDefaultOutput(input.Text.Trim());
            output.Text = preferences.Output ?? "";
            updatingDeleteUi = true;
            try
            {
                delete.IsChecked = preferences.DeleteOriginal; // false on fresh install
                deleteConfirmedForSession = preferences.DeleteOriginal;
            }
            finally { updatingDeleteUi = false; }
            autoIdentify.IsChecked = preferences.AutoIdentify;
            online.IsChecked = preferences.Online;
            loadCovers.IsChecked = preferences.LoadCovers;
            saveCover.IsChecked = preferences.SaveCover;
            UpdateOnlineOptionAvailability(true);
            chdmanPath.Text = preferences.ChdmanPath ?? "";

            string platform = preferences.ManualPlatform is "Auto" or "PS1" or "PS2"
                ? preferences.ManualPlatform : "PS2";
            manualPlatform.SelectedItem = platform;
            UpdateManualMediaItems(platform);
            string media = preferences.ManualMedia ?? "Auto";
            var mediaItems = manualMedia.ItemsSource as string[] ?? new[] { "Auto", "CD", "DVD" };
            manualMedia.SelectedItem = mediaItems.Contains(media) ? media : "Auto";
            manualVersion.SelectedItem = preferences.ManualVersion == "v4" ? "v4" : "v5";
            SetCodecChecks(cdCodecChoices, preferences.ManualCdCodecs);
            SetCodecChecks(dvdCodecChoices, preferences.ManualDvdCodecs);
            cdHunk.Value = Math.Clamp(preferences.ManualCdHunk, 2448, 1048576);
            dvdHunk.Value = Math.Clamp(preferences.ManualDvdHunk, 2048, 1048576);
            manualThreadsAuto.IsChecked = preferences.ManualThreadsAuto;
            int logical = Math.Max(1, MachineInfo.LogicalProcessors);
            threads.Maximum = logical;
            threads.Value = Math.Clamp(preferences.ManualThreads, 1, logical);

            customProfiles.Clear();
            customProfiles.AddRange(EncoderProfiles.SanitizeCustomProfiles(preferences.CustomProfiles));
            if (customProfiles.Count != (preferences.CustomProfiles?.Count ?? 0))
                pendingPreferenceError = (pendingPreferenceError.Length > 0 ? pendingPreferenceError + " " : "")
                    + "Invalid custom profile entries were ignored.";

            selectedCustomId = "";
            customDirty = false;
            compressionOptionsExpanded = preferences.CompressionOptionsExpanded;
            UpdateCompressionVisibility();
            var requestedCustom = customProfiles.FirstOrDefault(c =>
                string.Equals(c.Id, preferences.Profile, StringComparison.OrdinalIgnoreCase));
            if (requestedCustom != null)
            {
                selectedProfile = EncoderProfileKind.Custom;
                selectedCustomId = requestedCustom.Id;
                ApplyCustomToControls(requestedCustom);
                profileUserChosen = true;
            }
            else
            {
                var parsedProfile = EncoderProfiles.Parse(preferences.Profile);
                if (parsedProfile.HasValue)
                {
                    selectedProfile = parsedProfile.Value;
                    profileUserChosen = true;
                }
                else
                {
                    selectedProfile = EncoderProfileKind.Ps2Performance;
                    profileUserChosen = false;
                }
                if (selectedProfile != EncoderProfileKind.Manual)
                    ApplyPresetToControls(selectedProfile);
            }

            bool chdmanPreferenceCorrected = false;
            preferences.ChdmanPreference = ChdmanSelector.NormalizePreference(preferences.ChdmanPreference);
            if (preferences.ChdmanPreference == ChdmanSelector.PreferenceAmdZen3
                && !ChdmanSelector.IsPreferenceAvailable(BundledTools.Cpu, preferences.ChdmanPreference))
            {
                preferences.ChdmanPreference = ChdmanSelector.PreferenceAuto;
                chdmanPreferenceCorrected = true;
                pendingPreferenceError = (pendingPreferenceError.Length > 0 ? pendingPreferenceError + " " : "")
                    + "Saved AMD Zen 3 CHDman selection is incompatible on this CPU; Automatic selected.";
            }
            RefreshChdmanSelectionUi();

            logAutoSize = preferences.LogHeight <= 0;
            logHeight = logAutoSize ? 180 : Math.Clamp(preferences.LogHeight, 110, 620);
            logPanel?.ApplyPreferences(preferences.LogFilter, preferences.LogAutoScroll,
                logAutoSize ? 0 : logHeight);
            ApplyLogLayoutState();
            logPanel?.SetMaximizedState(false);

            UpdateSpace();
            queueItems.Clear();
            UpdateQueueUi();
            UpdateManualApplicability();
            startupExplicitFiles.Clear();
            startupExplicitFiles.AddRange((preferences.ExplicitFiles ?? new List<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p)));
            explicitSelectionDirty = false;

            var missing = AppPreferences.MissingPaths(preferences);
            foreach (string path in startupExplicitFiles)
            {
                if (!File.Exists(path) && !missing.Contains(path, StringComparer.OrdinalIgnoreCase))
                    missing.Add(path);
            }
            if (missing.Count > 0)
            {
                pathNotice.Title = Localization.T("Saved paths unavailable");
                pathNotice.Message = string.Join("\n", missing.Select(p =>
                    Localization.T("Not available") + ": " + p));
                pathNotice.IsOpen = true;
                AutomationProperties.SetName(pathNotice, pathNotice.Title + " — " + pathNotice.Message);
                foreach (string path in missing)
                    activityLog.Add(Localization.T("Warning:") + " "
                        + Localization.T("saved path unavailable") + ": " + path, LogSeverity.Warning);
            }
            else pathNotice.IsOpen = false;

            if (!string.IsNullOrEmpty(pendingPreferenceInfo))
            {
                string notice = pendingPreferenceInfo == "Preferences migrated to schema 2."
                    ? Localization.T("Preferences migrated to schema 2.")
                    : pendingPreferenceInfo;
                activityLog.Add(Localization.T("Preferences") + ": " + notice, LogSeverity.Info);
                pendingPreferenceInfo = "";
            }
            if (!string.IsNullOrEmpty(pendingPreferenceError))
            {
                string notice = pendingPreferenceError.StartsWith("Preferences could not be read")
                    ? Localization.T("Preferences could not be read; defaults used: ")
                        + pendingPreferenceError["Preferences could not be read; defaults used: ".Length..]
                    : pendingPreferenceError;
                activityLog.Add(Localization.T("Preferences") + ": " + notice, LogSeverity.Warning);
                pendingPreferenceError = "";
            }
            bool extractionLimitCorrected = ApplyExtractionLimitPreference();
            UpdateChdmanStatusText();
            UpdateSelectedGame();
            UpdateProfileUi();
            UpdateCompatibility();
            UpdateStartEnabled();

            string profileLabel = selectedProfile == EncoderProfileKind.Custom
                ? customProfiles.FirstOrDefault(c => c.Id == selectedCustomId)?.Name ?? Localization.T("Custom profile")
                : Localization.T(EncoderProfiles.Find(selectedProfile).NameKey);
            activityLog.Add((startupFresh ? Localization.T("Fresh install ready")
                : Localization.T("Preferences restored")) + " · " + Localization.T("Profile") + ": " + profileLabel
                + " · " + Localization.T("Queue") + ": 0", LogSeverity.Info);
            if (chdmanPreferenceCorrected || extractionLimitCorrected)
            {
                try { AppPreferences.Save(PreferencesPath, SnapshotPreferences()); }
                catch (Exception ex)
                {
                    string message = "Preferences save failed: " + ex.Message;
                    activityLog.Add(message, LogSeverity.Error);
                    CrashReporter.Write(message);
                }
            }
            if (startupMissingPaths > 0)
                logPanel?.Invalidate();
            logPanel?.Refresh(true);
        }
        finally
        {
            loadingPreferences = false;
        }
    }

    static void SetCodecChecks(List<CheckBox> choices, string codecs)
    {
        var selected = new HashSet<string>((codecs ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);
        foreach (var choice in choices)
            choice.IsChecked = selected.Contains((string)choice.Tag);
    }

    void UpdateManualMediaItems(string platform)
    {
        string[] allowed = platform == "PS1" ? new[] { "Auto", "CD" } : new[] { "Auto", "CD", "DVD" };
        manualMedia.ItemsSource = allowed;
        if (manualMedia.SelectedItem is not string current || !allowed.Contains(current))
            manualMedia.SelectedItem = "Auto";
    }

    static string ComputeDefaultOutput(string inputPath) =>
        string.IsNullOrWhiteSpace(inputPath) ? "" : Path.Combine(inputPath.Trim(), "otimizados");

    void FollowInputFolder()
    {
        string previous = defaultOutput;
        defaultOutput = ComputeDefaultOutput(input.Text.Trim());
        if (string.IsNullOrWhiteSpace(output.Text)
            || (!string.IsNullOrWhiteSpace(previous)
                && string.Equals(output.Text.Trim(), previous, StringComparison.OrdinalIgnoreCase)))
        {
            suppressInputEvents = true;
            try { output.Text = defaultOutput; }
            finally { suppressInputEvents = false; }
        }
    }

    int SelectedExtractionLimitMiB() => extractionLimitCombo.SelectedIndex switch
    {
        1 => 64,
        2 => 128,
        3 => 256,
        4 => 512,
        _ => 0
    };

    bool ApplyExtractionLimitPreference()
    {
        bool corrected = false;
        int original = preferences.ExtractionLimitMiB;
        int mib = original;
        if (ExtractionMemoryPolicy.ValidateManual(mib, MachineInfo.TotalPhysicalMemoryBytes).Length > 0)
        {
            mib = 0;
            corrected = true;
            preferences.ExtractionLimitMiB = 0;
            activityLog?.Add(Localization.IsPortuguese
                ? "Preferências: limite de memória de extração de " + original
                    + " MiB não é utilizável nesta máquina; limite automático restaurado."
                : "Preferences: extraction memory limit " + original
                    + " MiB is not usable on this machine; automatic limit restored.",
                LogSeverity.Warning);
            logPanel?.Invalidate();
        }
        extractionLimitCombo.SelectedIndex = mib switch { 64 => 1, 128 => 2, 256 => 3, 512 => 4, _ => 0 };
        // Apply before any queue analysis opens an archive in this process.
        ExtractionMemoryPolicy.ApplyAtStartup(mib);
        return corrected;
    }

    string SelectedChdmanPreference()
    {
        int index = chdmanSelectionCombo.SelectedIndex;
        if (index >= 0 && index < chdmanPreferenceKeys.Count) return chdmanPreferenceKeys[index];
        return ChdmanSelector.NormalizePreference(preferences.ChdmanPreference);
    }

    void RefreshChdmanSelectionUi()
    {
        updatingChdmanSelection = true;
        try
        {
            bool compatible = ChdmanSelector.IsPreferenceAvailable(BundledTools.Cpu,
                ChdmanSelector.PreferenceAmdZen3);
            var keys = new List<string> { ChdmanSelector.PreferenceAuto };
            var labels = new List<string> { Localization.T("Automatic (recommended)") };
            if (compatible)
            {
                keys.Add(ChdmanSelector.PreferenceAmdZen3);
                labels.Add(Localization.T("AMD Zen 3 optimized"));
            }
            keys.Add(ChdmanSelector.PreferenceGenericX64);
            labels.Add(Localization.T("Generic x64"));
            chdmanPreferenceKeys.Clear();
            chdmanPreferenceKeys.AddRange(keys);
            chdmanSelectionCombo.ItemsSource = labels;
            string current = ChdmanSelector.NormalizePreference(preferences.ChdmanPreference);
            int index = keys.IndexOf(current);
            if (index < 0) index = 0;
            chdmanSelectionCombo.SelectedIndex = index;
        }
        finally { updatingChdmanSelection = false; }
    }

    void UpdateChdmanStatusText()
    {
        var selection = BundledTools.Selection;
        if (chdmanStatusText == null) return;
        if (selection == null)
        {
            chdmanStatusText.Text = Localization.T("Active CHDman") + ": "
                + Localization.T("Unavailable")
                + (!string.IsNullOrEmpty(BundledTools.PreparationError)
                    ? " — " + BundledTools.PreparationError : "");
            return;
        }
        chdmanStatusText.Text = Localization.T("MAME version") + ": " + selection.Version
            + " • " + Localization.T("Active binary") + ": " + selection.DisplayName
            + " (" + selection.FileName + ")\n"
            + Localization.T("Selection reason") + ": " + selection.Reason;
        AutomationProperties.SetName(chdmanStatusText, chdmanStatusText.Text);
    }

    async Task ApplyChdmanSelectionAsync()
    {
        if (running) return;
        await chdmanGate.WaitAsync();
        try
        {
            if (running) return;
            if (runtimePreparationTask != null && !runtimePrepared)
            {
                try { await runtimePreparationTask.ConfigureAwait(true); } catch (Exception) { }
                if (closed) return;
            }
            string preference = SelectedChdmanPreference();
            bool compatible = ChdmanSelector.IsPreferenceAvailable(BundledTools.Cpu,
                ChdmanSelector.PreferenceAmdZen3);
            if (preference == ChdmanSelector.PreferenceAmdZen3 && !compatible)
            {
                preference = ChdmanSelector.PreferenceAuto;
                activityLog?.Add(Localization.T("Saved AMD Zen 3 CHDman selection is incompatible; Automatic used."),
                    LogSeverity.Warning);
            }
            preferences.ChdmanPreference = preference;
            SavePreferences();
            string customPath = chdmanPath.Text.Trim();
            stagedChdmanPath = customPath;
            stagedChdmanPreference = preference;
            try
            {
                await Task.Run(() => BundledTools.Stage(new EncoderSettings
                {
                    ChdmanPath = customPath,
                    ChdmanPreference = preference
                }));
            }
            catch (Exception ex)
            {
                activityLog?.Add(Localization.T("Tool preparation failed") + ": "
                    + (string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message), LogSeverity.Warning);
            }
            if (closed) return;
            RefreshChdmanSelectionUi();
            UpdateChdmanStatusText();
            logPanel?.Invalidate();
        }
        finally { chdmanGate.Release(); }
    }

    AppPreferences SnapshotPreferences()
    {
        return new AppPreferences
        {
            SchemaVersion = 2,
            Input = input.Text.Trim(),
            Output = output.Text.Trim(),
            ChdmanPath = chdmanPath.Text.Trim(),
            ChdmanPreference = SelectedChdmanPreference(),
            Language = Localization.Language,
            Profile = profileUserChosen ? SelectedProfileId() : "",
            Online = online.IsChecked == true,
            AutoIdentify = autoIdentify.IsChecked == true,
            LoadCovers = loadCovers.IsChecked == true,
            SaveCover = saveCover.IsChecked == true,
            DeleteOriginal = delete.IsChecked == true,
            CustomProfiles = customProfiles.Select(c => c.Copy()).ToList(),
            CompressionOptionsExpanded = compressionOptionsExpanded,
            ManualPlatform = manualPlatform.SelectedItem as string ?? "PS2",
            ManualMedia = manualMedia.SelectedItem as string ?? "Auto",
            ManualVersion = manualVersion.SelectedItem as string ?? "v5",
            ManualCdCodecs = SelectedCodecs(cdCodecChoices),
            ManualDvdCodecs = SelectedCodecs(dvdCodecChoices),
            ManualCdHunk = double.IsFinite(cdHunk.Value) ? (int)cdHunk.Value : 19584,
            ManualDvdHunk = double.IsFinite(dvdHunk.Value) ? (int)dvdHunk.Value : 4096,
            ManualThreadsAuto = manualThreadsAuto.IsChecked == true,
            ManualThreads = double.IsFinite(threads.Value)
                ? (int)Math.Clamp(threads.Value, 1, Math.Max(1, MachineInfo.LogicalProcessors))
                : Math.Max(1, MachineInfo.LogicalProcessors),
            LogFilter = logPanel?.FilterKey ?? "All",
            LogAutoScroll = logPanel?.AutoScrollControl.IsChecked != false,
            ExtractionLimitMiB = SelectedExtractionLimitMiB(),
            ExplicitFiles = !explicitSelectionDirty && startupExplicitFiles.Count > 0
                ? new List<string>(startupExplicitFiles)
                : explicitDisplayFiles.Count > 0
                    ? new List<string>(explicitDisplayFiles)
                    : new List<string>(explicitQueueFiles),
            LogHeight = logMaximized || logAutoSize ? 0 : (logPanel?.PanelHeight ?? logHeight)
        };
    }

    string SelectedProfileId()
    {
        if (selectedProfile == EncoderProfileKind.Custom)
            return string.IsNullOrWhiteSpace(selectedCustomId) ? "custom" : selectedCustomId;
        return EncoderProfiles.Id(selectedProfile);
    }

    void UpdateOnlineOptionAvailability(bool settingsEnabled)
    {
        bool onlineEnabled = settingsEnabled && online.IsChecked == true;
        autoIdentify.IsEnabled = onlineEnabled;
        loadCovers.IsEnabled = onlineEnabled;
        saveCover.IsEnabled = onlineEnabled && loadCovers.IsChecked == true;
    }

    void OnOnlineOptionChanged()
    {
        if (loadingPreferences) return;
        UpdateOnlineOptionAvailability(!running);
        if (online.IsChecked != true || loadCovers.IsChecked != true)
        {
            coverStore.Clear();
            CloseCoverViewer();
        }
        SavePreferences();
        UpdateSelectedGame();
    }

    void SavePreferences()
    {
        if (loadingPreferences) return;
        try
        {
            preferences = SnapshotPreferences();
            AppPreferences.Save(PreferencesPath, preferences);
        }
        catch (Exception ex)
        {
            activityLog?.Add("Preferences save failed: " + ex.Message, LogSeverity.Error);
            logPanel?.Invalidate();
        }
    }

    static FrameworkElement SettingsSection(string titleKey)
    {
        var label = VisualTheme.Label(Localization.T(titleKey));
        label.Margin = new Thickness(0, 4, 0, 0);
        return label;
    }

    UIElement BuildToolSettings()
    {
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(Heading("Settings", AppGlyph.Settings));
        body.Children.Add(VisualTheme.Text(Localization.T(
            "Leave paths blank to use the tools included with this application."), 12));

        body.Children.Add(SettingsSection("General"));
        body.Children.Add(Field("Language", language,
            Localization.IsPortuguese ? "Idioma da interface. A escolha é salva automaticamente."
                : "Interface language. Your choice is saved automatically."));

        body.Children.Add(SettingsSection("Performance"));
        manualThreadsAuto.Content = Localization.T("Automatic threads");
        AutomationProperties.SetName(manualThreadsAuto, Localization.T("Automatic threads"));
        AutomationProperties.SetHelpText(manualThreadsAuto, OptionHelp.Threads);
        body.Children.Add(WithHelp(manualThreadsAuto, "Automatic threads", OptionHelp.Threads));
        var threadField = Field("Thread limit", threads, OptionHelp.Threads);
        body.Children.Add(threadField);
        body.Children.Add(Field("Extraction memory", extractionLimitCombo, OptionHelp.ExtractionMemory));
        body.Children.Add(Field("CHDman", chdmanSelectionCombo, OptionHelp.ChdmanSelection));
        chdmanStatusText.TextWrapping = TextWrapping.Wrap;
        chdmanStatusText.Text = Localization.T("MAME version") + ": " + ChdmanSelector.MameVersion
            + " • " + Localization.T("Active binary") + ": "
            + (BundledTools.Selection?.DisplayName ?? Localization.T("Unavailable"))
            + "\n" + Localization.T("Selection reason") + ": "
            + (BundledTools.Selection?.Reason ?? BundledTools.PreparationError ?? "");
        body.Children.Add(chdmanStatusText);
        body.Children.Add(Field("chdman.exe", PathRow(chdmanPath, "chdman.exe", true), OptionHelp.ChdmanPath));

        body.Children.Add(SettingsSection("Metadata and covers"));
        body.Children.Add(WithHelp(autoIdentify, "Identify games automatically", OptionHelp.AutoIdentify));
        body.Children.Add(WithHelp(online, "Look up online information", OptionHelp.Online));
        body.Children.Add(WithHelp(loadCovers, "Load covers online", OptionHelp.LoadCovers));
        body.Children.Add(WithHelp(saveCover, "Save game cover next to the CHD file", OptionHelp.SaveCover));

        ToolTipService.SetToolTip(resetDefaults, OptionHelp.Reset);
        VisualTheme.Secondary(resetDefaults);
        AppIcons.SetButton(resetDefaults, AppGlyph.Restore, Localization.T("Reset defaults"));
        AutomationProperties.SetName(resetDefaults, Localization.T("Reset defaults"));
        body.Children.Add(resetDefaults);
        var page = new StackPanel { Padding = new Thickness(16, 14, 16, 16), Spacing = 14 };
        page.Children.Add(VisualTheme.Card(body, 16));
        toolSettingsPage = new ScrollViewer
        {
            Content = page, Background = null,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        return toolSettingsPage;
    }

    Grid PathRow(TextBox box, string labelKey, bool file = false)
    {
        var choose = new Button { MinHeight = VisualTheme.ControlSmall };
        VisualTheme.Secondary(choose);
        AppIcons.SetButton(choose, file ? AppGlyph.OpenFile : AppGlyph.Folder,
            Localization.T("Browse…"), null, AppIcons.SizeSmall);
        choose.Padding = new Thickness(10, 4, 10, 4);
        AutomationProperties.SetName(choose,
            Localization.T("Browse…") + " — " + Localization.T(labelKey));
        choose.Click += async (_, _) =>
        {
            try
            {
                if (file)
                {
                    var picker = new FileOpenPicker();
                    WinRT.Interop.InitializeWithWindow.Initialize(picker,
                        WinRT.Interop.WindowNative.GetWindowHandle(this));
                    picker.FileTypeFilter.Add(".exe");
                    var selected = await picker.PickSingleFileAsync();
                    if (selected != null) box.Text = selected.Path;
                }
                else
                {
                    var picker = new FolderPicker();
                    WinRT.Interop.InitializeWithWindow.Initialize(picker,
                        WinRT.Interop.WindowNative.GetWindowHandle(this));
                    picker.FileTypeFilter.Add("*");
                    var folder = await picker.PickSingleFolderAsync();
                    if (folder != null) box.Text = folder.Path;
                }
            }
            catch (Exception ex)
            {
                activityLog?.Add("Browse: " + ex.Message, LogSeverity.Error);
                logPanel?.Invalidate();
            }
        };
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(box);
        Grid.SetColumn(choose, 1);
        row.Children.Add(choose);
        return row;
    }

    void RestoreDefaults()
    {
        if (running) return;
        loadingPreferences = true;
        try
        {
            selectedProfile = EncoderProfileKind.Ps2Performance;
            selectedCustomId = "";
            customDirty = false;
            profileUserChosen = true;
            ApplyPresetToControls(EncoderProfileKind.Ps2Performance);
            compressionOptionsExpanded = true;
            compressionOptionsUserHeight = null;
            manualThreadsAuto.IsChecked = true;
            threads.Value = Math.Max(1, MachineInfo.LogicalProcessors);
            autoIdentify.IsChecked = true;
            online.IsChecked = true;
            loadCovers.IsChecked = true;
            saveCover.IsChecked = false;
            updatingDeleteUi = true;
            try
            {
                delete.IsChecked = false;
                deleteConfirmedForSession = false;
                deleteConfirmPanel.Visibility = Visibility.Collapsed;
            }
            finally { updatingDeleteUi = false; }
            extractionLimitCombo.SelectedIndex = 0;
            ExtractionMemoryPolicy.ApplyAtStartup(0);
            chdmanPath.Text = "";
            preferences.ChdmanPreference = ChdmanSelector.PreferenceAuto;
            RefreshChdmanSelectionUi();
        }
        finally { loadingPreferences = false; }
        UpdateOnlineOptionAvailability(!running);
        UpdateManualApplicability();
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        SavePreferences();
        _ = ApplyChdmanSelectionAsync();
        UpdateSelectedGame();
        activityLog.Add(Localization.T("Defaults restored."), LogSeverity.Info);
        logPanel?.Invalidate();
    }

    void ApplyControlLabels()
    {
        int limitIndex = extractionLimitCombo.SelectedIndex;
        updatingExtractionLimitItems = true;
        try
        {
            extractionLimitCombo.ItemsSource = new[]
            {
                Localization.IsPortuguese ? "Automático" : "Auto", "64 MiB", "128 MiB", "256 MiB", "512 MiB"
            };
            extractionLimitCombo.SelectedIndex = Math.Clamp(limitIndex, 0, 4);
        }
        finally
        {
            updatingExtractionLimitItems = false;
        }
        input.PlaceholderText = Localization.T("Folder containing your games");
        output.PlaceholderText = Localization.T("CHD destination");
        chdmanPath.PlaceholderText = Localization.T("Automatic (bundled)");
        autoIdentify.Content = Localization.T("Identify games automatically");
        online.Content = Localization.T("Look up online information");
        loadCovers.Content = Localization.T("Load covers online");
        saveCover.Content = Localization.T("Save game cover next to the CHD file");
        delete.Content = Localization.T("Delete source archive after verified success");
        aboutChanges.Header = Localization.T("Changelog");
        AppIcons.SetButton(resetDefaults, AppGlyph.Restore, Localization.T("Reset defaults"));
        manualThreadsAuto.Content = Localization.T("Automatic threads");
        AppIcons.SetButton(saveProfileButton, AppGlyph.Save, Localization.T("Save profile"));
        AutomationProperties.SetName(saveProfileButton, Localization.T("Save profile"));
        AutomationProperties.SetHelpText(saveProfileButton, OptionHelp.SaveProfile);
        ToolTipService.SetToolTip(saveProfileButton, HelpText(OptionHelp.SaveProfile));
        confirmDelete.Content = Localization.T("Confirm deletion");
        cancelDelete.Content = Localization.T("Cancel");
        deleteConfirmText.Text = Localization.T("Delete originals confirmation");
        UpdateCompressionVisibility();
        AutomationProperties.SetName(profileSelector, Localization.T("Conversion profile"));
        AutomationProperties.SetHelpText(profileSelector, OptionHelp.Profile);
        ToolTipService.SetToolTip(profileSelector, HelpText(OptionHelp.Profile));
        AutomationProperties.SetName(chdmanSelectionCombo, Localization.T("CHDman"));
        AutomationProperties.SetHelpText(chdmanSelectionCombo, OptionHelp.ChdmanSelection);
        ToolTipService.SetToolTip(chdmanSelectionCombo, HelpText(OptionHelp.ChdmanSelection));
        if (!running) RefreshApplicationStatus(true);
        AppIcons.SetButton(navConversion, AppGlyph.Conversion, Localization.T("Conversion"),
            null, AppIcons.SizeNav);
        AppIcons.SetButton(navSettings, AppGlyph.Settings, Localization.T("Settings"),
            null, AppIcons.SizeNav);
        AppIcons.SetButton(navAbout, AppGlyph.About, Localization.T("About"),
            null, AppIcons.SizeNav);
        AutomationProperties.SetName(navConversion, Localization.T("Conversion"));
        AutomationProperties.SetName(navSettings, Localization.T("Settings"));
        AutomationProperties.SetName(navAbout, Localization.T("About"));
        RefreshChdmanSelectionUi();
        UpdateChdmanStatusText();
        UpdateNavStyles();
        UpdateHeaderStatus();
    }

    void SetSettingsEnabled(bool enabled)
    {
        settingsLocked = !enabled;
        toolSettingsPage.IsEnabled = enabled;
        language.IsEnabled = resetDefaults.IsEnabled = chdmanPath.IsEnabled = enabled;
        extractionLimitCombo.IsEnabled = enabled;
        chdmanSelectionCombo.IsEnabled = enabled;
        manualThreadsAuto.IsEnabled = enabled;
        threads.IsEnabled = enabled && manualThreadsAuto.IsChecked != true;
        input.IsEnabled = output.IsEnabled = browseInput.IsEnabled = browseOutput.IsEnabled = enabled;
        selectFilesButton.IsEnabled = selectFolderButton.IsEnabled = refreshQueue.IsEnabled = enabled;
        queueList.IsEnabled = delete.IsEnabled = online.IsEnabled = enabled;
        saveCover.IsEnabled = enabled && online.IsChecked == true && loadCovers.IsChecked == true;
        autoIdentify.IsEnabled = enabled && online.IsChecked == true;
        loadCovers.IsEnabled = enabled && online.IsChecked == true;
        profileSelector.IsEnabled = enabled;
        saveProfileButton.IsEnabled = enabled;
        compressionToggle.IsEnabled = true;
        manualPlatform.IsEnabled = manualMedia.IsEnabled = manualVersion.IsEnabled = enabled;
        UpdateManualApplicability();
        start.IsEnabled = enabled && !compatibilityBlocked && queueItems.Any(i => i.Valid);
        UpdateStartEnabled();
    }
}
