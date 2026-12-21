using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

sealed partial class MainWindow
{
    static StackPanel Heading(string titleKey, AppGlyph glyph)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        row.Children.Add(AppIcons.Create(glyph, AppIcons.SizeHeading, VisualTheme.Accent));
        var title = VisualTheme.SectionTitle(Localization.T(titleKey));
        title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);
        return row;
    }

    Border BuildFilesCard()
    {
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Heading("Files (Origin and Destination)", AppGlyph.Files));
        body.Children.Add(BuildPathField("Origin folder", input, browseInput));

        dropZone.Background = VisualTheme.Inset;
        dropZone.BorderBrush = VisualTheme.Outline;
        dropZone.BorderThickness = new Thickness(1);
        dropZone.Padding = new Thickness(9, 7, 9, 7);
        var dropBody = new Grid { ColumnSpacing = 6 };
        dropBody.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dropBody.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dropBody.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dropBody.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var plus = AppIcons.Create(AppGlyph.Add, AppIcons.SizeStandard, VisualTheme.Accent);
        plus.VerticalAlignment = VerticalAlignment.Center;
        dropBody.Children.Add(plus);
        dropText.Text = Localization.T("Drag and drop files or folders here");
        dropText.VerticalAlignment = VerticalAlignment.Center;
        dropText.FontSize = 11;
        Grid.SetColumn(dropText, 1);
        dropBody.Children.Add(dropText);
        VisualTheme.Secondary(selectFilesButton);
        VisualTheme.Secondary(selectFolderButton);
        AppIcons.SetButton(selectFilesButton, AppGlyph.OpenFile, Localization.T("Select files"),
            null, AppIcons.SizeSmall);
        AppIcons.SetButton(selectFolderButton, AppGlyph.Folder, Localization.T("Select folder"),
            null, AppIcons.SizeSmall);
        selectFilesButton.Padding = new Thickness(8, 3, 8, 3);
        selectFolderButton.Padding = new Thickness(8, 3, 8, 3);
        selectFilesButton.MinHeight = 28;
        selectFolderButton.MinHeight = 28;
        Grid.SetColumn(selectFilesButton, 2);
        dropBody.Children.Add(selectFilesButton);
        Grid.SetColumn(selectFolderButton, 3);
        dropBody.Children.Add(selectFolderButton);
        dropZone.Child = dropBody;
        dropZone.AllowDrop = true;
        AutomationProperties.SetName(dropZone, Localization.T("Drag and drop files or folders here"));
        body.Children.Add(dropZone);

        pathNotice.IsOpen = false;
        AutomationProperties.SetName(pathNotice, Localization.T("Saved paths unavailable"));
        body.Children.Add(pathNotice);

        body.Children.Add(BuildPathField("Destination folder", output, browseOutput));
        body.Children.Add(spaceText);

        var queueHeader = new Grid { ColumnSpacing = 8 };
        queueHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        queueHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        queueSummary.VerticalAlignment = VerticalAlignment.Center;
        queueSummary.Text = Localization.T("Queue") + " · 0";
        queueHeader.Children.Add(queueSummary);
        VisualTheme.Secondary(refreshQueue);
        AppIcons.SetButton(refreshQueue, AppGlyph.Refresh, Localization.T("Refresh queue"),
            null, AppIcons.SizeSmall);
        refreshQueue.MinHeight = 30;
        refreshQueue.Padding = new Thickness(9, 3, 9, 3);
        AutomationProperties.SetName(refreshQueue, Localization.T("Refresh queue"));
        Grid.SetColumn(refreshQueue, 1);
        queueHeader.Children.Add(refreshQueue);
        body.Children.Add(queueHeader);

        queueEmpty.Text = Localization.T("No files in the queue.");
        queueEmpty.Foreground = VisualTheme.Muted;
        body.Children.Add(queueEmpty);
        queueList.Background = VisualTheme.Inset;
        queueList.BorderBrush = VisualTheme.Outline;
        queueList.BorderThickness = new Thickness(1);
        queueList.CornerRadius = new CornerRadius(8);
        queueList.Padding = new Thickness(2);
        AutomationProperties.SetName(queueList, Localization.T("Processing queue"));
        body.Children.Add(queueList);
        var card = VisualTheme.Card(body, 12);
        card.AllowDrop = true;
        card.DragOver += dropZone_DragOverProxy;
        card.Drop += filesCard_DropProxy;
        card.DragLeave += filesCard_DragLeaveProxy;
        return card;
    }

    StackPanel BuildPathField(string labelKey, TextBox box, Button browse)
    {
        var stack = new Grid { ColumnSpacing = 6 };
        stack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
        stack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stack.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = VisualTheme.Meta(Localization.T(labelKey));
        label.VerticalAlignment = VerticalAlignment.Center;
        stack.Children.Add(label);
        box.HorizontalAlignment = HorizontalAlignment.Stretch;
        box.CornerRadius = new CornerRadius(8);
        Grid.SetColumn(box, 1);
        stack.Children.Add(box);
        AutomationProperties.SetName(box, Localization.T(labelKey));
        string help = ReferenceEquals(box, input) ? OptionHelp.Input : OptionHelp.Output;
        ToolTipService.SetToolTip(box, HelpText(help));
        AutomationProperties.SetHelpText(box, help);
        VisualTheme.Secondary(browse);
        AppIcons.SetButton(browse, AppGlyph.Folder, Localization.T("Browse…"),
            null, AppIcons.SizeSmall);
        browse.Padding = new Thickness(8, 3, 8, 3);
        browse.MinHeight = 32;
        AutomationProperties.SetName(browse, Localization.T("Browse…") + " — " + Localization.T(labelKey));
        Grid.SetColumn(browse, 2);
        stack.Children.Add(browse);
        var wrapper = new StackPanel();
        wrapper.Children.Add(stack);
        return wrapper;
    }

    Border BuildConversionCard()
    {
        var body = BuildConversionSettings();
        return VisualTheme.Card(body, 12);
    }

    Border BuildGameCard()
    {
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Heading("Game information", AppGlyph.Game));
        game.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(game, Localization.T("Current game"));
        body.Children.Add(game);
        return VisualTheme.Card(body, 12);
    }

    Border BuildProcessingCard()
    {
        var body = new StackPanel { Spacing = 7 };
        var header = new Grid { ColumnSpacing = 10 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = Heading("Processing", AppGlyph.Processing);
        heading.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(heading);

        var metrics = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
        metrics.Children.Add(MetricBlock("Elapsed", elapsed));
        metrics.Children.Add(MetricBlock("Remaining · est.", etaText));
        metrics.Children.Add(MetricBlock("Speed", speedText));
        Grid.SetColumn(metrics, 1);
        header.Children.Add(metrics);
        body.Children.Add(header);

        var state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        state.Children.Add(status);
        currentStep.TextTrimming = TextTrimming.CharacterEllipsis;
        currentStep.VerticalAlignment = VerticalAlignment.Center;
        state.Children.Add(currentStep);
        body.Children.Add(state);

        var bars = new Grid { RowSpacing = 5, ColumnSpacing = 8 };
        bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
        bars.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bars.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        VisualTheme.Progress(stage, VisualTheme.Accent);
        VisualTheme.Progress(batch, VisualTheme.Teal);
        var stageLabel = VisualTheme.Meta(Localization.T("Current file"));
        stageLabel.VerticalAlignment = VerticalAlignment.Center;
        bars.Children.Add(stageLabel);
        Grid.SetColumn(stage, 1);
        bars.Children.Add(stage);
        stagePercent.HorizontalAlignment = HorizontalAlignment.Right;
        stagePercent.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(stagePercent, 2);
        bars.Children.Add(stagePercent);
        var queueLabel = VisualTheme.Meta(Localization.T("Queue"));
        queueLabel.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(queueLabel, 1);
        bars.Children.Add(queueLabel);
        Grid.SetRow(batch, 1);
        Grid.SetColumn(batch, 1);
        bars.Children.Add(batch);
        batchStatus.HorizontalAlignment = HorizontalAlignment.Right;
        batchStatus.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(batchStatus, 1);
        Grid.SetColumn(batchStatus, 2);
        bars.Children.Add(batchStatus);
        body.Children.Add(bars);
        progressCounts.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(progressCounts);
        AutomationProperties.SetName(stage, Localization.T("Current input progress"));
        AutomationProperties.SetName(batch, Localization.T("Queue progress"));
        AutomationProperties.SetName(progressCounts, Localization.T("Progress details"));

        actions.Children.Clear();
        VisualTheme.Primary(start);
        VisualTheme.Secondary(stop);
        VisualTheme.Destructive(stopNow);
        VisualTheme.Subtle(openOutput);
        start.AccessKey = "S";
        Describe(start, AppGlyph.Play, "Start conversion", OptionHelp.Start);
        Describe(stop, AppGlyph.Pause, "Pause after current", OptionHelp.Stop);
        Describe(stopNow, AppGlyph.Stop, "Stop now", OptionHelp.StopNow);
        Describe(openOutput, AppGlyph.OpenFile, "Open destination", OptionHelp.OpenOutput);
        VisualTheme.Secondary(retryFailed);
        Describe(retryFailed, AppGlyph.Refresh, "Retry failed", OptionHelp.RetryFailed);
        foreach (var command in new[] { start, stop, stopNow, retryFailed, openOutput })
        {
            command.Padding = new Thickness(11, 5, 11, 5);
            actions.Children.Add(command);
        }
        body.Children.Add(actions);
        return VisualTheme.Card(body, 12);
    }

    static StackPanel MetricBlock(string captionKey, TextBlock value)
    {
        var block = new StackPanel { Spacing = 0 };
        block.Children.Add(VisualTheme.Label(Localization.T(captionKey)));
        value.HorizontalAlignment = HorizontalAlignment.Left;
        block.Children.Add(value);
        return block;
    }

    static void Describe(Button button, AppGlyph glyph, string labelKey, string explanation)
    {
        string label = Localization.T(labelKey);
        button.Content = ActionLabel(glyph, label, button.Foreground);
        ToolTipService.SetToolTip(button, HelpText(explanation));
        AutomationProperties.SetName(button, label);
        AutomationProperties.SetHelpText(button, explanation);
    }

    static StackPanel ActionLabel(AppGlyph glyph, string label, Microsoft.UI.Xaml.Media.Brush foreground)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var icon = AppIcons.Create(glyph, AppIcons.SizeAction,
            foreground as SolidColorBrush ?? VisualTheme.Ink);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(icon);
        var caption = VisualTheme.Text(label, 12.5, true);
        caption.Foreground = foreground;
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(caption);
        return row;
    }

    Border BuildLogCard()
    {
        if (logPanel == null)
        {
            logPanel = new ActivityLogPanel(activityLog, this);
            logPanel.ToggleMaximizeRequested = ToggleLogMaximized;
            logPanel.SetHeight(logHeight);
            if (!logPrefsHooked)
            {
                logPrefsHooked = true;
                logPanel.PreferencesChanged = () =>
                {
                    if (loadingPreferences) return;
                    if (!logMaximized && !logAutoSize)
                        logHeight = logPanel.PanelHeight;
                    SavePreferences();
                };
            }
        }
        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var handle = new Grid { Height = 10, Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0)) };
        handle.Children.Add(new Border
        {
            Width = 54, Height = 3, CornerRadius = new CornerRadius(2),
            Background = VisualTheme.Outline,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        ToolTipService.SetToolTip(handle, Localization.T("Drag to resize the activity log"));
        AutomationProperties.SetName(handle, Localization.T("Resize activity log"));
        bool dragging = false;
        double startY = 0, startHeight = 0;
        handle.PointerPressed += (_, e) =>
        {
            if (logMaximized) return;
            dragging = true;
            startY = e.GetCurrentPoint(workspace).Position.Y;
            startHeight = logPanel.PanelHeight;
            handle.CapturePointer(e.Pointer);
        };
        handle.PointerMoved += (_, e) =>
        {
            if (!dragging) return;
            double y = e.GetCurrentPoint(workspace).Position.Y;
            double next = Math.Clamp(startHeight - (y - startY), 120, 620);
            logPanel.SetHeight(next);
        };
        handle.PointerReleased += (_, e) =>
        {
            if (!dragging) return;
            dragging = false;
            handle.ReleasePointerCapture(e.Pointer);
            logAutoSize = false;
            logHeight = logPanel.PanelHeight;
            SavePreferences();
        };
        handle.PointerCaptureLost += (_, _) => dragging = false;
        content.Children.Add(handle);
        Grid.SetRow(logPanel, 1);
        logPanel.VerticalAlignment = VerticalAlignment.Stretch;
        logPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        content.Children.Add(logPanel);
        return VisualTheme.Card(content, 10);
    }

    Border BuildTelemetryCard()
    {
        var body = new StackPanel { Spacing = 8 };
        var heading = new Grid { ColumnSpacing = 8 };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.Children.Add(Heading("System telemetry", AppGlyph.Telemetry));
        var range = VisualTheme.Meta(Localization.T("Performance") + " · " + Localization.T("last 90 s"));
        range.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(range, 1);
        heading.Children.Add(range);
        body.Children.Add(heading);
        telemetry.HorizontalAlignment = HorizontalAlignment.Stretch;
        telemetry.VerticalAlignment = VerticalAlignment.Stretch;
        telemetry.Height = 176;
        body.Children.Add(telemetry);
        return VisualTheme.Card(body, 12);
    }

    // ---- Log layout state ----
    void ApplyLogLayoutState()
    {
        if (logPanel == null || topArea == null || pageGrid == null) return;
        if (logMaximized)
        {
            topArea.Visibility = Visibility.Collapsed;
            pageGrid.RowDefinitions[0].Height = new GridLength(0);
            logRowDefinition.Height = new GridLength(1, GridUnitType.Star);
            logPanel.SetFill(true);
            logPanel.SetMaximizedState(true);
        }
        else
        {
            topArea.Visibility = Visibility.Visible;
            pageGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            logRowDefinition.Height = GridLength.Auto;
            logPanel.SetFill(false);
            logPanel.SetMaximizedState(false);
            if (logAutoSize) logHeight = AdaptiveLogHeight();
            logPanel.SetHeight(logHeight);
        }
    }

    double TopGridNaturalHeight()
    {
        double fh = filesCard?.ActualHeight ?? 0;
        double ch = conversionCard?.ActualHeight ?? 0;
        double gh = gameCard?.ActualHeight ?? 0;
        double th = telemetryCard?.ActualHeight ?? 0;
        return layoutMode switch
        {
            3 => Math.Max(Math.Max(fh, ch), Math.Max(gh, th)),
            2 => Math.Max(Math.Max(fh, ch), gh) + 12 + th,
            1 => Math.Max(fh, ch) + 12 + Math.Max(gh, th),
            _ => fh + ch + gh + th + 36
        };
    }

    double AdaptiveLogHeight()
    {
        double pageHeight = pageGrid?.ActualHeight ?? 0;
        if (pageHeight <= 0)
        {
            pageHeight = (workspace?.ActualHeight ?? 0) > 0 ? workspace.ActualHeight - 76 : 620;
        }
        if (logPanel == null) return Math.Clamp(pageHeight * 0.20, 140, 270);
        double topHeight = TopGridNaturalHeight();
        double procHeight = processingCard?.ActualHeight ?? 0;
        double logChrome = 40 + Math.Max(0, logPanel.ActualHeight - logPanel.LogScroller.ActualHeight);
        double remaining = pageHeight - topHeight - 10 - procHeight - logChrome;
        // Never collapse the central log below a window-scaled floor when tall top
        // content scrolls; the top workspace remains scrollable.
        double floor = Math.Clamp(pageHeight * 0.17, 140, 220);
        return Math.Clamp(Math.Max(remaining, floor), 140, 520);
    }

    void UpdateAdaptiveLogHeight()
    {
        if (logPanel == null || logMaximized || !logAutoSize) return;
        double next = AdaptiveLogHeight();
        if (Math.Abs(logPanel.PanelHeight - next) > 0.5)
        {
            logHeight = next;
            logPanel.SetHeight(next);
        }
    }

    void ToggleLogMaximized()
    {
        if (logPanel == null) return;
        logMaximized = !logMaximized;
        if (logMaximized)
        {
            logSavedHeight = logPanel.PanelHeight;
        }
        else
        {
            logHeight = logAutoSize ? AdaptiveLogHeight() : Math.Clamp(logSavedHeight, 120, 620);
        }
        ApplyLogLayoutState();
    }
}
