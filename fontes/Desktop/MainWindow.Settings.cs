using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

sealed partial class MainWindow
{
    bool updatingProfileSelector;

    StackPanel BuildConversionSettings()
    {
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Heading("Conversion", AppGlyph.Conversion));

        profileOptions.Clear();
        profileSelector.ItemsSource = null;
        profileSelector.MinHeight = VisualTheme.ControlSmall;
        profileSelector.MaxDropDownHeight = 320;
        AppIcons.SetButton(saveProfileButton, AppGlyph.Save, Localization.T("Save profile"));
        VisualTheme.Secondary(saveProfileButton);
        saveProfileButton.VerticalAlignment = VerticalAlignment.Bottom;
        saveProfileButton.MinHeight = VisualTheme.ControlSmall;
        AutomationProperties.SetName(saveProfileButton, Localization.T("Save profile"));
        AutomationProperties.SetHelpText(saveProfileButton, OptionHelp.SaveProfile);
        ToolTipService.SetToolTip(saveProfileButton, HelpText(OptionHelp.SaveProfile));
        var selectorRow = new Grid { ColumnSpacing = 6 };
        selectorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        selectorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        selectorRow.Children.Add(Field("Conversion profile", profileSelector, OptionHelp.Profile));
        Grid.SetColumn(saveProfileButton, 1);
        selectorRow.Children.Add(saveProfileButton);
        body.Children.Add(selectorRow);

        summaryBox.Background = VisualTheme.Inset;
        summaryBox.BorderBrush = VisualTheme.Outline;
        summaryBox.Padding = new Thickness(10, 7, 10, 7);
        var summary = new StackPanel { Spacing = 2 };
        summary.Children.Add(summaryTitle);
        summary.Children.Add(summaryText);
        summary.Children.Add(summaryMedia);
        summary.Children.Add(detectedText);
        summaryBox.Child = summary;
        body.Children.Add(summaryBox);

        compatibilityNotice.IsOpen = false;
        compatibilityNotice.Message = "";
        compatibilityNotice.Title = Localization.T("Profile incompatible with the queue");
        AutomationProperties.SetName(compatibilityNotice, compatibilityNotice.Title);
        body.Children.Add(compatibilityNotice);

        legacyWarning.IsOpen = false;
        legacyWarning.Message = OptionHelp.LegacyWarning;
        AutomationProperties.SetName(legacyWarning, OptionHelp.LegacyWarning);
        body.Children.Add(legacyWarning);

        VisualTheme.Secondary(compressionToggle);
        AppIcons.SetButton(compressionToggle, AppGlyph.Settings,
            Localization.T("Hide compression options"), null, AppIcons.SizeSmall);
        compressionToggle.HorizontalAlignment = HorizontalAlignment.Left;
        compressionToggle.Padding = new Thickness(9, 2, 9, 2);
        compressionToggle.MinHeight = 28;
        AutomationProperties.SetName(compressionToggle, Localization.T("Hide compression options"));
        AutomationProperties.SetHelpText(compressionToggle, OptionHelp.CompressionOptions);
        ToolTipService.SetToolTip(compressionToggle, HelpText(OptionHelp.CompressionOptions));
        body.Children.Add(compressionToggle);

        cdCodecs.Children.Clear();
        dvdCodecs.Children.Clear();
        cdCodecChoices.Clear();
        dvdCodecChoices.Clear();
        BuildManualPanel();
        compressionOptionsScroll.Content = manualPanel;
        compressionOptionsScroll.Padding = new Thickness(0, 2, 4, 2);
        compressionOptionsScroll.Visibility = Visibility.Visible;
        body.Children.Add(compressionOptionsScroll);

        compressionResizeHandle.Children.Clear();
        compressionResizeHandle.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        compressionResizeHandle.Children.Add(new Border
        {
            Width = 44, Height = 3, CornerRadius = new CornerRadius(2),
            Background = VisualTheme.Outline,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        AutomationProperties.SetName(compressionResizeHandle, Localization.T("Resize compression options"));
        ToolTipService.SetToolTip(compressionResizeHandle, Localization.T("Drag to resize compression options"));
        compressionResizeHandle.Visibility = Visibility.Visible;
        body.Children.Add(compressionResizeHandle);

        AutomationProperties.SetName(delete, Localization.T("Delete source archive after verified success"));
        AutomationProperties.SetHelpText(delete, OptionHelp.Delete);
        ToolTipService.SetToolTip(delete, HelpText(OptionHelp.Delete));
        confirmDelete.Content = Localization.T("Confirm deletion");
        cancelDelete.Content = Localization.T("Cancel");
        VisualTheme.Destructive(confirmDelete);
        VisualTheme.Secondary(cancelDelete);
        AutomationProperties.SetName(confirmDelete, Localization.T("Confirm deletion"));
        AutomationProperties.SetName(cancelDelete, Localization.T("Cancel"));
        deleteConfirmText.Text = Localization.T("Delete originals confirmation");
        deleteConfirmText.TextWrapping = TextWrapping.Wrap;
        var confirmButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        confirmButtons.Children.Add(confirmDelete);
        confirmButtons.Children.Add(cancelDelete);
        var confirmBody = new StackPanel { Spacing = 6 };
        confirmBody.Children.Add(deleteConfirmText);
        confirmBody.Children.Add(confirmButtons);
        deleteConfirmPanel.Child = confirmBody;
        deleteConfirmPanel.Visibility = Visibility.Collapsed;
        var deleteSection = new StackPanel { Spacing = 6 };
        deleteSection.Children.Add(WithHelp(delete, "Delete source archive after verified success", OptionHelp.Delete));
        deleteSection.Children.Add(deleteConfirmPanel);
        body.Children.Add(deleteSection);

        return body;
    }

    void BuildManualPanel()
    {
        manualPanel.Children.Clear();
        manualPanel.Spacing = 6;
        var presetNote = VisualTheme.Meta(Localization.T("Editing a predefined profile switches to Manual without changing the preset."));
        presetNote.TextWrapping = TextWrapping.Wrap;
        manualPanel.Children.Add(presetNote);

        manualPanel.Children.Add(VisualTheme.Pair(
            Field("Platform", manualPlatform, OptionHelp.Platform),
            Field("Media", manualMedia, OptionHelp.Media)));
        manualRow.Children.Clear();
        manualRow.ColumnDefinitions.Clear();
        manualRow.ColumnDefinitions.Add(new ColumnDefinition());
        manualRow.Children.Add(Field("CHD version", manualVersion, OptionHelp.ChdVersion));
        manualPanel.Children.Add(manualRow);

        cdCodecs.Orientation = Orientation.Horizontal;
        cdCodecs.Spacing = 10;
        dvdCodecs.Orientation = Orientation.Horizontal;
        dvdCodecs.Spacing = 10;
        string[] cdSelected = preservedCdCodecs == null ? new[] { "cdzs" }
            : preservedCdCodecs.Split(',', StringSplitOptions.RemoveEmptyEntries);
        string[] dvdSelected = preservedDvdCodecs == null ? new[] { "zstd" }
            : preservedDvdCodecs.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (cdCodecChoices.Count == 0)
        {
            BuildCodecChoices(cdCodecs, cdCodecChoices, new[]
            {
                ("cdlz", "LZMA: favors size"), ("cdzs", "Zstandard: balanced"),
                ("cdzl", "zlib: general purpose"), ("cdfl", "FLAC: CD audio")
            }, cdSelected);
            BuildCodecChoices(dvdCodecs, dvdCodecChoices, new[]
            {
                ("lzma", "LZMA: favors size"), ("zstd", "Zstandard: balanced"),
                ("zlib", "zlib: general purpose"), ("flac", "FLAC: audio"),
                ("huff", "Huffman: repeated patterns")
            }, dvdSelected);
        }
        else
        {
            cdCodecs.Children.Clear();
            dvdCodecs.Children.Clear();
            foreach (var choice in cdCodecChoices) cdCodecs.Children.Add(choice);
            foreach (var choice in dvdCodecChoices) dvdCodecs.Children.Add(choice);
        }

        manualCdGroup = new StackPanel { Spacing = 6 };
        manualCdGroup.Children.Add(Field("CD codecs", cdCodecs, OptionHelp.CdCodecs));
        manualPanel.Children.Add(manualCdGroup);

        manualDvdGroup = new StackPanel { Spacing = 6 };
        manualDvdGroup.Children.Add(Field("DVD codecs", dvdCodecs, OptionHelp.DvdCodecs));
        manualPanel.Children.Add(manualDvdGroup);

        cdHunkField = Field("CD hunk · bytes", cdHunk, OptionHelp.CdHunk);
        dvdHunkField = Field("DVD hunk · bytes", dvdHunk, OptionHelp.DvdHunk);
        var hunkRow = new Grid { ColumnSpacing = 8 };
        hunkRow.ColumnDefinitions.Add(new ColumnDefinition());
        hunkRow.ColumnDefinitions.Add(new ColumnDefinition());
        hunkRow.Children.Add(cdHunkField);
        Grid.SetColumn(dvdHunkField, 1);
        hunkRow.Children.Add(dvdHunkField);
        manualPanel.Children.Add(hunkRow);

        manualV4Note = VisualTheme.Meta(Localization.T(
            "CHD v4 uses the v4 wrapper: DEFLATE with fixed CD 9792 B / DVD 2048 B hunks. Codec and hunk choices do not apply."));
        manualV4Note.TextWrapping = TextWrapping.Wrap;
        manualPanel.Children.Add(manualV4Note);

        // Bind resize handle once the control tree is available.
        HookCompressionResizeHandle();
        UpdateCompressionVisibility();
    }

    bool compressionResizeHooked;

    void HookCompressionResizeHandle()
    {
        if (compressionResizeHooked || compressionResizeHandle == null) return;
        compressionResizeHooked = true;
        bool dragging = false;
        double startY = 0, startHeight = 0;
        compressionResizeHandle.PointerPressed += (_, e) =>
        {
            if (!compressionOptionsExpanded || running) return;
            dragging = true;
            startY = e.GetCurrentPoint(workspace).Position.Y;
            startHeight = compressionOptionsScroll.ActualHeight > 0
                ? compressionOptionsScroll.ActualHeight
                : compressionOptionsScroll.MaxHeight;
            compressionResizeHandle.CapturePointer(e.Pointer);
        };
        compressionResizeHandle.PointerMoved += (_, e) =>
        {
            if (!dragging) return;
            double y = e.GetCurrentPoint(workspace).Position.Y;
            double next = Math.Clamp(startHeight + (y - startY), 110, 420);
            compressionOptionsUserHeight = next;
            compressionOptionsScroll.MaxHeight = next;
        };
        compressionResizeHandle.PointerReleased += (_, e) =>
        {
            if (!dragging) return;
            dragging = false;
            compressionResizeHandle.ReleasePointerCapture(e.Pointer);
        };
        compressionResizeHandle.PointerCaptureLost += (_, _) => dragging = false;
    }

    void UpdateCompressionVisibility()
    {
        updatingCompressionToggle = true;
        try
        {
            string labelKey = compressionOptionsExpanded
                ? "Hide compression options" : "Show compression options";
            AppIcons.SetButton(compressionToggle, AppGlyph.Settings, Localization.T(labelKey),
                null, AppIcons.SizeSmall);
            AutomationProperties.SetName(compressionToggle, Localization.T(labelKey));
            AutomationProperties.SetHelpText(compressionToggle, OptionHelp.CompressionOptions);
            ToolTipService.SetToolTip(compressionToggle, HelpText(OptionHelp.CompressionOptions));
            manualPanel.Visibility = compressionOptionsExpanded ? Visibility.Visible : Visibility.Collapsed;
            compressionOptionsScroll.Visibility = compressionOptionsExpanded ? Visibility.Visible : Visibility.Collapsed;
            compressionResizeHandle.Visibility = compressionOptionsExpanded ? Visibility.Visible : Visibility.Collapsed;
            if (compressionOptionsExpanded)
            {
                double workspaceHeight = workspace?.ActualHeight > 0 ? workspace.ActualHeight : 800;
                double adaptive = Math.Clamp(workspaceHeight * 0.18, 110, 260);
                double maxHeight = Math.Max(110, workspaceHeight * 0.45);
                double height = compressionOptionsUserHeight.HasValue
                    ? Math.Clamp(compressionOptionsUserHeight.Value, 110, maxHeight)
                    : adaptive;
                compressionOptionsScroll.MaxHeight = height;
            }
        }
        finally { updatingCompressionToggle = false; }
    }

    void ToggleCompressionOptions()
    {
        compressionOptionsExpanded = !compressionOptionsExpanded;
        UpdateCompressionVisibility();
        UpdateSummary();
        if (!loadingPreferences) SavePreferences();
    }

    void BuildCodecChoices(StackPanel panel, List<CheckBox> choices,
        IEnumerable<(string Name, string Description)> codecs, IEnumerable<string> selected)
    {
        panel.Children.Clear();
        choices.Clear();
        var selectedSet = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, description) in codecs)
        {
            string caption = name + " — " + Localization.T(description);
            var choice = new CheckBox
            {
                Content = new TextBlock { Text = name, TextWrapping = TextWrapping.NoWrap },
                Tag = name,
                IsChecked = selectedSet.Contains(name),
                MinHeight = 28,
                MinWidth = 0,
                Padding = new Thickness(4, 0, 4, 0)
            };
            ToolTipService.SetToolTip(choice, Localization.T(description));
            AutomationProperties.SetName(choice, caption);
            choice.Checked += (_, _) =>
            {
                if (choices.Count(c => c.IsChecked == true) > 4)
                    choice.IsChecked = false;
                OnManualChanged();
            };
            choice.Unchecked += (_, _) => OnManualChanged();
            choices.Add(choice);
            panel.Children.Add(choice);
        }
    }

    static string SelectedCodecs(List<CheckBox> choices) =>
        string.Join(',', choices.Where(c => c.IsChecked == true).Select(c => (string)c.Tag));

    FrameworkElement Field(string labelKey, FrameworkElement control, string explanation)
    {
        var field = new StackPanel { Spacing = 4 };
        var caption = VisualTheme.Meta(Localization.T(labelKey));
        caption.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        field.Children.Add(WithHelp(caption, labelKey, explanation));
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        ToolTipService.SetToolTip(control, HelpText(explanation));
        if (control is Panel panel)
        {
            foreach (var child in panel.Children.OfType<FrameworkElement>())
                if (child is TextBox or ComboBox or NumberBox or CheckBox)
                {
                    AutomationProperties.SetName(child, Localization.T(labelKey));
                    AutomationProperties.SetHelpText(child, explanation);
                }
        }
        else if (control is TextBox or ComboBox or NumberBox or CheckBox)
        {
            AutomationProperties.SetName(control, Localization.T(labelKey));
            AutomationProperties.SetHelpText(control, explanation);
        }
        field.Children.Add(control);
        return field;
    }

    Grid WithHelp(FrameworkElement control, string labelKey, string explanation)
    {
        var help = new Button
        {
            Content = "?", Width = 24, Height = 24, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Flyout = new Flyout { Content = HelpText(explanation) }
        };
        VisualTheme.Quiet(help);
        string label = Localization.T(labelKey);
        AutomationProperties.SetName(help, (Localization.IsPortuguese ? "Ajuda: " : "Help: ") + label);
        ToolTipService.SetToolTip(help, Localization.IsPortuguese ? "Explicar esta opção" : "Explain this option");
        helpButtons.Add(help);
        var row = VisualTheme.Pair(control, help);
        row.ColumnDefinitions[1].Width = GridLength.Auto;
        row.ColumnSpacing = 6;
        return row;
    }

    static TextBlock HelpText(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, FontSize = 12
    };

    void RebuildProfileOptions()
    {
        updatingProfileSelector = true;
        try
        {
            profileOptions.Clear();
            foreach (var def in EncoderProfiles.All.Where(d => !d.IsManual))
                profileOptions.Add(new ProfileOption
                {
                    Id = def.Id, Kind = def.Kind, Label = Localization.T(def.NameKey)
                });
            foreach (var custom in customProfiles)
                profileOptions.Add(new ProfileOption
                {
                    Id = custom.Id, Kind = EncoderProfileKind.Custom, CustomId = custom.Id,
                    Label = custom.Name
                });
            var manual = EncoderProfiles.Find(EncoderProfileKind.Manual);
            profileOptions.Add(new ProfileOption
            {
                Id = manual.Id, Kind = EncoderProfileKind.Manual, Label = Localization.T(manual.NameKey)
            });
            profileSelector.ItemsSource = profileOptions.Select(o => o.Label).ToList();
            SyncProfileSelector();
        }
        finally { updatingProfileSelector = false; }
    }

    void SyncProfileSelector()
    {
        int index = profileOptions.FindIndex(o => selectedProfile == EncoderProfileKind.Custom
            ? o.Kind == EncoderProfileKind.Custom
                && string.Equals(o.CustomId, selectedCustomId, StringComparison.OrdinalIgnoreCase)
            : o.Kind == selectedProfile);
        if (index < 0) index = profileOptions.FindIndex(o => o.Kind == EncoderProfileKind.Manual);
        updatingProfileSelector = true;
        try { profileSelector.SelectedIndex = index; }
        finally { updatingProfileSelector = false; }
    }

    void OnProfileSelectionChanged()
    {
        if (updatingProfileSelector || loadingPreferences || running) return;
        int index = profileSelector.SelectedIndex;
        if (index < 0 || index >= profileOptions.Count) return;
        var option = profileOptions[index];
        if (option.Kind == EncoderProfileKind.Custom)
        {
            var custom = customProfiles.FirstOrDefault(c =>
                string.Equals(c.Id, option.CustomId, StringComparison.OrdinalIgnoreCase));
            if (custom != null) SelectCustomProfile(custom, true);
            return;
        }
        if (selectedProfile == EncoderProfileKind.Custom && customDirty)
            AddActivity(Localization.T("Unsaved custom profile changes discarded."), LogSeverity.Info);
        SelectProfile(option.Kind, true);
    }

    void SelectProfile(EncoderProfileKind kind, bool userInitiated)
    {
        if (running) return;
        if (kind == EncoderProfileKind.Custom) return;
        selectedProfile = kind;
        selectedCustomId = "";
        customDirty = false;
        if (kind != EncoderProfileKind.Manual) ApplyPresetToControls(kind);
        if (userInitiated) profileUserChosen = true;
        SyncProfileSelector();
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        if (userInitiated) SavePreferences();
    }

    void SelectCustomProfile(CustomConversionProfile custom, bool userInitiated)
    {
        if (running || custom == null) return;
        selectedProfile = EncoderProfileKind.Custom;
        selectedCustomId = custom.Id;
        customDirty = false;
        ApplyCustomToControls(custom);
        if (userInitiated) profileUserChosen = true;
        SyncProfileSelector();
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        if (userInitiated) SavePreferences();
    }

    void ApplyPresetToControls(EncoderProfileKind kind)
    {
        var def = EncoderProfiles.Find(kind);
        if (def.IsManual) return;
        updatingManualUi = true;
        try
        {
            string platform = kind is EncoderProfileKind.Ps1Performance or EncoderProfileKind.Ps1Smallest
                ? "PS1" : kind == EncoderProfileKind.LegacyV4 ? "Auto" : "PS2";
            manualPlatform.SelectedItem = platform;
            UpdateManualMediaItems(platform);
            manualMedia.SelectedItem = "Auto";
            manualVersion.SelectedItem = kind == EncoderProfileKind.LegacyV4 ? "v4" : "v5";
            var cd = def.Cd ?? new ProfileVariant { Codecs = "cdzs", Hunk = 19584 };
            var dvd = def.Dvd ?? new ProfileVariant { Codecs = "zstd", Hunk = 4096 };
            SetCodecChecks(cdCodecChoices, cd.Codecs);
            SetCodecChecks(dvdCodecChoices, dvd.Codecs);
            cdHunk.Value = cd.Hunk;
            dvdHunk.Value = dvd.Hunk;
        }
        finally { updatingManualUi = false; }
    }

    void ApplyCustomToControls(CustomConversionProfile custom)
    {
        updatingManualUi = true;
        try
        {
            string platform = custom.Platform is "Auto" or "PS1" or "PS2" ? custom.Platform : "PS2";
            manualPlatform.SelectedItem = platform;
            UpdateManualMediaItems(platform);
            string media = custom.Media ?? "Auto";
            var items = manualMedia.ItemsSource as string[] ?? new[] { "Auto", "CD", "DVD" };
            manualMedia.SelectedItem = items.Contains(media) ? media : "Auto";
            manualVersion.SelectedItem = custom.Version == "v4" ? "v4" : "v5";
            SetCodecChecks(cdCodecChoices, custom.CdCodecs);
            SetCodecChecks(dvdCodecChoices, custom.DvdCodecs);
            cdHunk.Value = Math.Clamp(custom.CdHunk, 2448, 1048576);
            dvdHunk.Value = Math.Clamp(custom.DvdHunk, 2048, 1048576);
        }
        finally { updatingManualUi = false; }
    }

    void ApplySettingsToControls(EncoderSettings settings)
    {
        updatingManualUi = true;
        try
        {
            string platform = settings.AutoDetectSystem ? "Auto" : settings.Platform == "PS1" ? "PS1" : "PS2";
            manualPlatform.SelectedItem = platform;
            UpdateManualMediaItems(platform);
            string media = settings.ForceMedia is "CD" or "DVD" ? settings.ForceMedia : "Auto";
            manualMedia.SelectedItem = media;
            manualVersion.SelectedItem = settings.LegacyCompatibility ? "v4" : "v5";
            SetCodecChecks(cdCodecChoices, settings.Cd);
            SetCodecChecks(dvdCodecChoices, settings.Dvd);
            cdHunk.Value = settings.CdHunk;
            dvdHunk.Value = settings.DvdHunk;
        }
        finally { updatingManualUi = false; }
    }

    void UpdateProfileUi()
    {
        RebuildProfileOptions();
        saveProfileButton.IsEnabled = !running;
        UpdateCompressionVisibility();
        UpdateLegacyWarning();
        UpdateManualApplicability();
        UpdateSummary();
        UpdateHeaderStatus();
    }

    void UpdateManualApplicability()
    {
        updatingManualUi = true;
        try
        {
            string platform = manualPlatform.SelectedItem as string ?? "PS2";
            string media = manualMedia.SelectedItem as string ?? "Auto";
            string version = manualVersion.SelectedItem as string ?? "v5";
            bool ps1 = platform == "PS1";

            string[] allowedMedia = ps1 ? new[] { "Auto", "CD" } : new[] { "Auto", "CD", "DVD" };
            var currentItems = manualMedia.ItemsSource as string[];
            if (currentItems == null || !currentItems.SequenceEqual(allowedMedia))
            {
                manualMedia.ItemsSource = allowedMedia;
                string wanted = allowedMedia.Contains(media) ? media : "Auto";
                manualMedia.SelectedItem = wanted;
                media = manualMedia.SelectedItem as string ?? "Auto";
            }

            bool v4 = version == "v4";
            bool showCd = media != "DVD";
            bool showDvd = !ps1 && media != "CD";
            if (manualCdGroup != null) manualCdGroup.Visibility = showCd ? Visibility.Visible : Visibility.Collapsed;
            if (manualDvdGroup != null) manualDvdGroup.Visibility = showDvd ? Visibility.Visible : Visibility.Collapsed;
            if (cdHunkField != null) cdHunkField.Visibility = showCd ? Visibility.Visible : Visibility.Collapsed;
            if (dvdHunkField != null) dvdHunkField.Visibility = showDvd ? Visibility.Visible : Visibility.Collapsed;
            bool editable = !v4 && !running;
            if (manualV4Note != null) manualV4Note.Visibility = v4 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var choice in cdCodecChoices)
                choice.IsEnabled = editable && showCd;
            foreach (var choice in dvdCodecChoices)
                choice.IsEnabled = editable && showDvd;
            cdHunk.IsEnabled = editable && showCd;
            dvdHunk.IsEnabled = editable && showDvd;
            manualPlatform.IsEnabled = !running;
            manualMedia.IsEnabled = !running;
            manualVersion.IsEnabled = !running;
        }
        finally { updatingManualUi = false; }
    }

    void UpdateLegacyWarning()
    {
        bool manualV4 = selectedProfile is EncoderProfileKind.Manual or EncoderProfileKind.Custom
            && string.Equals(manualVersion.SelectedItem as string, "v4", StringComparison.OrdinalIgnoreCase);
        legacyWarning.IsOpen = selectedProfile == EncoderProfileKind.LegacyV4 || manualV4;
        legacyWarning.Title = Localization.T("Legacy compatibility");
        legacyWarning.Message = OptionHelp.LegacyWarning;
        AutomationProperties.SetName(legacyWarning, legacyWarning.Title + " — " + legacyWarning.Message);
    }

    void OnManualChanged()
    {
        if (loadingPreferences || updatingManualUi || running) return;
        if (selectedProfile == EncoderProfileKind.Custom)
        {
            customDirty = true;
            UpdateProfileUi();
            UpdateCompatibility();
            UpdateStartEnabled();
            return;
        }
        if (selectedProfile != EncoderProfileKind.Manual)
        {
            selectedProfile = EncoderProfileKind.Manual;
            selectedCustomId = "";
            customDirty = false;
            SyncProfileSelector();
            AddActivity(Localization.T("Preset unchanged; switched to Manual mode."), LogSeverity.Info);
            SavePreferences();
        }
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        if (selectedProfile == EncoderProfileKind.Manual) SavePreferences();
    }

    EncoderSettings ReadManualSettingsInto(EncoderSettings settings)
    {
        string platform = manualPlatform.SelectedItem as string ?? "PS2";
        string media = manualMedia.SelectedItem as string ?? "Auto";
        string version = manualVersion.SelectedItem as string ?? "v5";
        int threadLimit = double.IsFinite(threads.Value)
            ? (int)Math.Clamp(threads.Value, 1, Math.Max(1, MachineInfo.LogicalProcessors))
            : Math.Max(1, MachineInfo.LogicalProcessors);
        EncoderProfiles.SetManualSettings(settings, platform, media, version,
            SelectedCodecs(cdCodecChoices), SelectedCodecs(dvdCodecChoices),
            double.IsFinite(cdHunk.Value) ? (int)cdHunk.Value : 19584,
            double.IsFinite(dvdHunk.Value) ? (int)dvdHunk.Value : 4096,
            manualThreadsAuto.IsChecked == true, threadLimit, Math.Max(1, MachineInfo.LogicalProcessors));
        settings.Profile = EncoderProfiles.IdManual;
        settings.ProfileName = Localization.T("Manual");
        return settings;
    }

    EncoderSettings ReadCustomSettingsInto(EncoderSettings settings, string customId, string name)
    {
        ReadManualSettingsInto(settings);
        settings.Profile = customId;
        settings.ProfileName = name;
        return settings;
    }

    EncoderSettings BuildSettingsFromUi()
    {
        var settings = new EncoderSettings
        {
            Input = input.Text.Trim(),
            Output = output.Text.Trim(),
            Online = online.IsChecked == true,
            Delete = delete.IsChecked == true,
            SaveCover = saveCover.IsChecked == true,
            ChdmanPath = chdmanPath.Text.Trim(),
            ChdmanPreference = SelectedChdmanPreference(),
            ExtractionLimitMiB = SelectedExtractionLimitMiB(),
            ThreadsAuto = manualThreadsAuto.IsChecked == true,
            Threads = double.IsFinite(threads.Value)
                ? (int)Math.Clamp(threads.Value, 1, Math.Max(1, MachineInfo.LogicalProcessors))
                : Math.Max(1, MachineInfo.LogicalProcessors),
            CoverProvider = info =>
            {
                if (info == null) return null;
                return coverStore.Find(info.Serial, info.System)
                    ?? coverStore.Find(info.OriginalSerial, info.System);
            },
            QueueFiles = explicitQueueFiles.Count > 0 ? new List<string>(explicitQueueFiles) : new List<string>()
        };
        if (selectedProfile == EncoderProfileKind.Custom)
        {
            string customName = customProfiles.FirstOrDefault(c =>
                string.Equals(c.Id, selectedCustomId, StringComparison.OrdinalIgnoreCase))?.Name ?? "";
            ReadCustomSettingsInto(settings, selectedCustomId.Length > 0 ? selectedCustomId : EncoderProfiles.NewCustomId(),
                customName);
        }
        else if (selectedProfile == EncoderProfileKind.Manual)
        {
            ReadManualSettingsInto(settings);
        }
        else
        {
            EncoderProfiles.ApplyPreset(settings, selectedProfile);
        }
        // Performance, original deletion, cover saving and online/tool choices are
        // independent of profiles and always sourced from their single UI origin.
        settings.Online = online.IsChecked == true;
        settings.Delete = delete.IsChecked == true;
        settings.SaveCover = saveCover.IsChecked == true;
        settings.ChdmanPath = chdmanPath.Text.Trim();
        settings.ChdmanPreference = SelectedChdmanPreference();
        settings.ExtractionLimitMiB = SelectedExtractionLimitMiB();
        settings.ThreadsAuto = manualThreadsAuto.IsChecked == true;
        settings.Threads = settings.ThreadsAuto
            ? Math.Max(1, MachineInfo.LogicalProcessors)
            : (double.IsFinite(threads.Value)
                ? (int)Math.Clamp(threads.Value, 1, Math.Max(1, MachineInfo.LogicalProcessors))
                : Math.Max(1, MachineInfo.LogicalProcessors));
        return settings;
    }

    MediaKind SelectedMedia()
    {
        QueueItem item = selectedQueueItem ?? queueItems.FirstOrDefault();
        if (item == null) return MediaKind.Unknown;
        return item.Media == "DVD" ? MediaKind.DVD : item.Media == "CD" ? MediaKind.CD : MediaKind.Unknown;
    }

    void UpdateSummary()
    {
        var detected = selectedQueueItem;
        MediaKind media = detected?.Media == "DVD" ? MediaKind.DVD
            : detected?.Media == "CD" ? MediaKind.CD : MediaKind.Unknown;
        var settings = BuildSettingsFromUi();
        summaryTitle.Text = Localization.T(compressionOptionsExpanded
            ? "Effective compression settings" : "Effective configuration");
        string detectedLabel = detected == null ? "" : detected.Name;
        var lines = compressionOptionsExpanded
            ? EncoderProfiles.DescribeEffectiveSettings(settings, media, detectedLabel)
            : EncoderProfiles.DescribeCompactSettings(settings, media, detectedLabel);
        summaryText.Text = string.Join("\n", lines);
        if (selectedProfile is EncoderProfileKind.Manual or EncoderProfileKind.Custom)
        {
            string manualError = selectedProfile == EncoderProfileKind.Custom
                ? ValidateCurrentCustom(includeName: false) : EncoderProfiles.ValidateManual(settings);
            if (manualError.Length > 0)
                summaryMedia.Text = Localization.T("Validation") + ": " + Localization.T(manualError);
            else if (selectedProfile == EncoderProfileKind.Custom && customDirty)
                summaryMedia.Text = Localization.T("Unsaved changes; use Save profile to update.");
            else
                summaryMedia.Text = "";
        }
        else
        {
            summaryMedia.Text = "";
        }

        string detectedTextValue = Localization.T("No media selected");
        if (detected != null)
        {
            string sys = detected.System.Length > 0 ? detected.System : Localization.T("Analyzing");
            string med = detected.Media.Length > 0 ? detected.Media : "—";
            detectedTextValue = detected.Name + " · " + sys + " · " + med;
        }
        else if (queueItems.Count > 0)
        {
            detectedTextValue = queueItems.Count + " " + (queueItems.Count == 1 ? "item" : "items");
        }
        detectedText.Text = Localization.T("Detected") + ": " + detectedTextValue;
    }

    CustomConversionProfile SelectedStoredCustom() => customProfiles.FirstOrDefault(c =>
        string.Equals(c.Id, selectedCustomId, StringComparison.OrdinalIgnoreCase));

    string SuggestedProfileName()
    {
        if (selectedProfile == EncoderProfileKind.Custom)
            return SelectedStoredCustom()?.Name ?? Localization.T("Custom profile");
        if (selectedProfile == EncoderProfileKind.Manual)
            return Localization.T("My custom profile");
        return Localization.T(EncoderProfiles.Find(selectedProfile).NameKey) + " "
            + Localization.T("custom");
    }

    string ValidateCurrentCustom(bool includeName)
    {
        return ValidateCustomDraft(SelectedStoredCustom()?.Name ?? "",
            selectedCustomId.Length > 0 ? selectedCustomId : null);
    }

    string ValidateCustomDraft(string name, string ignoreId)
    {
        name = (name ?? "").Trim();
        string nameError = EncoderProfiles.ValidateCustomProfileName(name, customProfiles, ignoreId);
        if (nameError.Length > 0) return nameError;
        var settings = new EncoderSettings();
        ReadManualSettingsInto(settings);
        var candidate = EncoderProfiles.CaptureCustomProfile(
            string.IsNullOrWhiteSpace(ignoreId) ? EncoderProfiles.NewCustomId() : ignoreId, name, settings);
        string parameterError = EncoderProfiles.ValidateCustomProfile(candidate);
        return parameterError;
    }

    (bool Ok, string Error) CommitSaveProfile(string name, bool updateExisting)
    {
        if (running) return (false, "Wait for the current input before closing.");
        name = (name ?? "").Trim();
        if (updateExisting)
        {
            var existing = SelectedStoredCustom();
            if (selectedProfile != EncoderProfileKind.Custom || existing == null)
                return (false, "Select a custom profile to update.");
            string updateError = ValidateCustomDraft(name, existing.Id);
            if (updateError.Length > 0) return (false, updateError);
            var settings = new EncoderSettings();
            ReadManualSettingsInto(settings);
            var updated = EncoderProfiles.CaptureCustomProfile(existing.Id, name, settings);
            int index = customProfiles.FindIndex(c =>
                string.Equals(c.Id, existing.Id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0) customProfiles[index] = updated;
            customDirty = false;
            profileUserChosen = true;
            SavePreferences();
            AddActivity(Localization.T("Custom profile updated:") + " " + updated.Name, LogSeverity.Info);
            UpdateProfileUi();
            UpdateCompatibility();
            UpdateStartEnabled();
            return (true, "");
        }
        if (customProfiles.Count >= 50)
            return (false, "Maximum of 50 custom profiles reached.");
        string error = ValidateCustomDraft(name, null);
        if (error.Length > 0) return (false, error);
        var draft = new EncoderSettings();
        ReadManualSettingsInto(draft);
        var candidate = EncoderProfiles.CaptureCustomProfile(EncoderProfiles.NewCustomId(), name, draft);
        customProfiles.Add(candidate);
        selectedProfile = EncoderProfileKind.Custom;
        selectedCustomId = candidate.Id;
        customDirty = false;
        profileUserChosen = true;
        SavePreferences();
        AddActivity(Localization.T("Custom profile saved:") + " " + candidate.Name, LogSeverity.Info);
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        return (true, "");
    }

    void CommitDeleteCustomProfile(string id)
    {
        if (running) return;
        var existing = customProfiles.FirstOrDefault(c =>
            string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing == null) return;
        customProfiles.Remove(existing);
        if (string.Equals(selectedCustomId, existing.Id, StringComparison.OrdinalIgnoreCase))
        {
            selectedProfile = EncoderProfileKind.Manual;
            selectedCustomId = "";
            customDirty = false;
        }
        SavePreferences();
        AddActivity(Localization.T("Custom profile deleted:") + " " + existing.Name, LogSeverity.Info);
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
    }

    ContentDialog CreateSaveProfileDialog(out TextBox nameBox, out TextBlock errorText,
        out bool[] deleteRequested, out Button deleteButton)
    {
        bool isCustom = selectedProfile == EncoderProfileKind.Custom && SelectedStoredCustom() != null;
        var deleteFlag = new[] { false };
        deleteRequested = deleteFlag;
        deleteButton = null;
        var dialog = new ContentDialog
        {
            XamlRoot = workspace?.XamlRoot,
            Title = Localization.T("Save profile"),
            CloseButtonText = Localization.T("Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (isCustom)
        {
            dialog.PrimaryButtonText = Localization.T("Update profile");
            dialog.SecondaryButtonText = Localization.T("Save as new profile");
        }
        else
        {
            dialog.PrimaryButtonText = Localization.T("Save profile");
        }
        var panel = new StackPanel { Spacing = 8, MinWidth = 320 };
        string explanation = isCustom
            ? Localization.T("Update existing custom profile confirmation")
            : Localization.T("Saving creates a custom profile; predefined profiles are never overwritten.");
        var info = VisualTheme.Text(explanation, 12);
        info.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(info);
        var label = VisualTheme.Meta(Localization.T("Profile name"));
        panel.Children.Add(label);
        nameBox = new TextBox
        {
            Text = SuggestedProfileName(), PlaceholderText = Localization.T("Profile name"),
            MinHeight = VisualTheme.ControlSmall
        };
        AutomationProperties.SetName(nameBox, Localization.T("Profile name"));
        AutomationProperties.SetHelpText(nameBox, Localization.T("Custom profile name help"));
        panel.Children.Add(nameBox);
        errorText = VisualTheme.Meta("");
        errorText.Foreground = VisualTheme.DangerText;
        errorText.TextWrapping = TextWrapping.Wrap;
        errorText.Visibility = Visibility.Collapsed;
        panel.Children.Add(errorText);
        if (isCustom)
        {
            var delete = new Button
            {
                Content = Localization.T("Delete profile"), MinHeight = 28,
                Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left
            };
            VisualTheme.Subtle(delete);
            AutomationProperties.SetName(delete, Localization.T("Delete profile"));
            delete.Click += (_, _) => { deleteFlag[0] = true; dialog.Hide(); };
            deleteButton = delete;
            panel.Children.Add(delete);
        }
        dialog.Content = panel;
        return dialog;
    }

    async Task ShowSaveProfileDialogAsync()
    {
        if (running) return;
        var dialog = CreateSaveProfileDialog(out var nameBox, out var errorText,
            out var deleteRequested, out _);
        bool isCustom = selectedProfile == EncoderProfileKind.Custom && SelectedStoredCustom() != null;
        void Validate(ContentDialogButtonClickEventArgs args, bool updateExisting)
        {
            string error = ValidateCustomDraft(nameBox.Text, updateExisting ? selectedCustomId : null);
            if (error.Length > 0)
            {
                args.Cancel = true;
                errorText.Text = Localization.T("Validation") + ": " + Localization.T(error);
                errorText.Visibility = Visibility.Visible;
            }
        }
        dialog.PrimaryButtonClick += (_, args) => Validate(args, isCustom);
        if (isCustom)
            dialog.SecondaryButtonClick += (_, args) => Validate(args, false);
        var result = await dialog.ShowAsync();
        if (deleteRequested[0])
        {
            await ConfirmDeleteCustomProfileAsync();
            return;
        }
        if (result == ContentDialogResult.Primary)
        {
            var commit = CommitSaveProfile(nameBox.Text, isCustom);
            if (!commit.Ok)
            {
                AddActivity("ERROR: " + Localization.T("Validation") + ": " + Localization.T(commit.Error),
                    LogSeverity.Warning);
                logPanel?.Invalidate();
            }
        }
        else if (result == ContentDialogResult.Secondary && isCustom)
        {
            var commit = CommitSaveProfile(nameBox.Text, false);
            if (!commit.Ok)
            {
                AddActivity("ERROR: " + Localization.T("Validation") + ": " + Localization.T(commit.Error),
                    LogSeverity.Warning);
                logPanel?.Invalidate();
            }
        }
    }

    async Task ConfirmDeleteCustomProfileAsync()
    {
        var existing = SelectedStoredCustom();
        if (existing == null) return;
        var dialog = new ContentDialog
        {
            XamlRoot = workspace?.XamlRoot,
            Title = Localization.T("Delete profile"),
            Content = string.Format(CultureInfo.InvariantCulture,
                Localization.T("Delete custom profile confirmation"), existing.Name),
            PrimaryButtonText = Localization.T("Delete profile"),
            CloseButtonText = Localization.T("Cancel"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            CommitDeleteCustomProfile(existing.Id);
    }

    ContentDialog CreateSaveProfileDialogForTest(out TextBox nameBox, out Button deleteButton) =>
        CreateSaveProfileDialog(out nameBox, out _, out _, out deleteButton);

    void UpdateCompatibility()
    {
        var check = EncoderProfiles.CheckCompatibility(selectedProfile, queueItems,
            selectedProfile is EncoderProfileKind.Manual or EncoderProfileKind.Custom ? BuildSettingsFromUi() : null);
        compatibilityBlocked = check.Blocked;
        bool invalidOnly = queueItems.Count > 0 && queueItems.All(i => !i.Valid);
        if (check.Blocked)
        {
            string recommendation = EncoderProfiles.Parse(check.RecommendationId) is EncoderProfileKind rec
                ? Localization.T(EncoderProfiles.Find(rec).NameKey) : check.RecommendationId;
            string message = check.Code switch
            {
                "ps1-profile-mismatch" => Localization.IsPortuguese
                    ? "A fila contém itens PS2 ou DVD. Use " + recommendation + " ou o perfil Manual."
                    : "The queue contains PS2 or DVD items. Use " + recommendation + " or Manual.",
                "ps2-profile-mismatch" => Localization.IsPortuguese
                    ? "A fila contém itens PS1. Use " + recommendation + " ou o perfil Manual."
                    : "The queue contains PS1 items. Use " + recommendation + " or Manual.",
                "manual-platform-ps1" => Localization.IsPortuguese
                    ? "A plataforma manual PS1 não aceita PS2/DVD. Ajuste a plataforma ou escolha " + recommendation + "."
                    : "Manual PS1 platform cannot process PS2/DVD items. Adjust the platform or choose " + recommendation + ".",
                "manual-platform-ps2" => Localization.IsPortuguese
                    ? "A plataforma manual PS2 não aceita PS1. Ajuste a plataforma ou escolha " + recommendation + "."
                    : "Manual PS2 platform cannot process PS1 items. Adjust the platform or choose " + recommendation + ".",
                "manual-media-cd" => Localization.IsPortuguese
                    ? "O tipo de mídia manual CD não aceita DVD. Ajuste o tipo de mídia."
                    : "Manual CD media does not accept DVD items. Adjust the media type.",
                "manual-media-dvd" => Localization.IsPortuguese
                    ? "O tipo de mídia manual DVD não aceita CD. Ajuste o tipo de mídia."
                    : "Manual DVD media does not accept CD items. Adjust the media type.",
                _ => Localization.IsPortuguese ? "Perfil incompatível com a fila." : "Profile incompatible with the queue."
            };
            compatibilityNotice.Title = Localization.T("Profile incompatible with the queue");
            compatibilityNotice.Message = message;
            compatibilityNotice.IsOpen = true;
            AutomationProperties.SetName(compatibilityNotice, compatibilityNotice.Title + " — " + message);
        }
        else if (invalidOnly)
        {
            compatibilityBlocked = true;
            compatibilityNotice.Title = Localization.T("No valid items in the queue");
            compatibilityNotice.Message = Localization.T("Review the invalid items marked in the queue.");
            compatibilityNotice.IsOpen = true;
            AutomationProperties.SetName(compatibilityNotice, compatibilityNotice.Title + " — " + compatibilityNotice.Message);
        }
        else
        {
            compatibilityNotice.IsOpen = false;
        }
        UpdateStartEnabled();
    }

    void UpdateStartEnabled()
    {
        bool hasValid = queueItems.Any(i => i.Valid);
        // Starting while a queue analysis is debouncing/in flight would run a queue
        // that does not match the current input; Start waits for analysis to settle.
        start.IsEnabled = !settingsLocked && !running && !closed && hasValid
            && !compatibilityBlocked && !analysisPending;
        retryFailed.IsEnabled = !settingsLocked && !running && !closed && !analysisPending;
        if (!running)
        {
            stop.IsEnabled = false;
            stopNow.IsEnabled = false;
        }
        openOutput.IsEnabled = !string.IsNullOrWhiteSpace(output.Text);
    }

    // ---- Delete originals confirmation (main panel) ----
    void OnDeleteCheckboxChanged()
    {
        if (loadingPreferences || updatingDeleteUi) return;
        if (delete.IsChecked == true)
        {
            if (!deleteConfirmedForSession)
            {
                updatingDeleteUi = true;
                try
                {
                    delete.IsChecked = false;
                    deleteConfirmText.Text = Localization.T("Delete originals confirmation");
                    deleteConfirmPanel.Visibility = Visibility.Visible;
                }
                finally { updatingDeleteUi = false; }
                return;
            }
            SavePreferences();
        }
        else
        {
            deleteConfirmedForSession = false;
            deleteConfirmPanel.Visibility = Visibility.Collapsed;
            SavePreferences();
        }
    }

    void ConfirmDeleteOption()
    {
        if (running) return;
        deleteConfirmedForSession = true;
        updatingDeleteUi = true;
        try
        {
            delete.IsChecked = true;
            deleteConfirmPanel.Visibility = Visibility.Collapsed;
        }
        finally { updatingDeleteUi = false; }
        SavePreferences();
        AddActivity(Localization.T("Delete originals enabled after confirmation."), LogSeverity.Warning);
        logPanel?.Invalidate();
    }

    void CancelDeleteOption()
    {
        updatingDeleteUi = true;
        try
        {
            delete.IsChecked = false;
            deleteConfirmedForSession = false;
            deleteConfirmPanel.Visibility = Visibility.Collapsed;
        }
        finally { updatingDeleteUi = false; }
        SavePreferences();
    }
}
