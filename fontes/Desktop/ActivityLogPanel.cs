using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

/// <summary>
/// Central operational log: visible by default, adaptive/resizable/maximizable,
/// internal scroll, timestamped severity colours with textual tokens, stage tags,
/// filters/copy/export and persisted event-driven auto-scroll (no idle polling).
/// </summary>
sealed class ActivityLogPanel : Grid
{
    readonly ActivityLog source;
    readonly ScrollViewer scroller;
    readonly RichTextBlock output;
    readonly ComboBox filter;
    readonly CheckBox autoScroll;
    readonly Button copy;
    readonly Button export;
    readonly Button maximize;
    readonly WrapPanel toolbar;
    readonly TextBlock titleLabel;
    readonly TextBlock caption;
    readonly Grid headerGrid;
    readonly Window owner;
    long lastSequence;
    long lastRenderedSequence;
    long firstRenderedSequence;
    string lastFilter = "";
    string lastExportPath = "";
    string lastRenderedStage = "";
    string lastRenderedContext = "";
    int rendered;
    int refreshScheduled;
    bool closed;
    bool fill;
    bool maximized;
    bool applyingPreferences;
    double panelHeight = 180;

    public Action ToggleMaximizeRequested;
    public Action PreferencesChanged;

    public ActivityLogPanel(ActivityLog source, Window owner)
    {
        this.source = source;
        this.owner = owner;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        headerGrid = new Grid { RowSpacing = 6 };
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var titleRow = new Grid { ColumnSpacing = 8 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(AppIcons.Create(AppGlyph.Log, AppIcons.SizeHeading, VisualTheme.Accent));
        titleLabel = VisualTheme.SectionTitle(Localization.T("Activity log"));
        titleLabel.VerticalAlignment = VerticalAlignment.Center;
        title.Children.Add(titleLabel);
        caption = VisualTheme.Meta("");
        caption.VerticalAlignment = VerticalAlignment.Center;
        title.Children.Add(caption);
        titleRow.Children.Add(title);

        maximize = new Button { MinHeight = 28, Padding = new Thickness(8, 3, 8, 3) };
        VisualTheme.Secondary(maximize);
        AppIcons.SetButton(maximize, AppGlyph.Maximize, Localization.T("Maximize log"),
            null, AppIcons.SizeSmall);
        AutomationProperties.SetName(maximize, Localization.T("Maximize log"));
        ToolTipService.SetToolTip(maximize, Localization.T("Maximize or restore the activity log panel."));
        AutomationProperties.SetHelpText(maximize, Localization.T("Maximize or restore the activity log panel."));
        maximize.Click += (_, _) => ToggleMaximizeRequested?.Invoke();
        Grid.SetColumn(maximize, 1);
        titleRow.Children.Add(maximize);
        headerGrid.Children.Add(titleRow);

        toolbar = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 6 };
        filter = new ComboBox
        {
            MinWidth = 104, MinHeight = 30,
            ItemsSource = new[] { "All", "Steps", "Warnings", "Errors" }, SelectedIndex = 0
        };
        AutomationProperties.SetName(filter, Localization.T("Log severity filter"));
        ToolTipService.SetToolTip(filter, Localization.T("Show all entries or only the selected severity."));
        AutomationProperties.SetHelpText(filter, Localization.T("Show all entries or only the selected severity."));
        toolbar.Children.Add(filter);

        autoScroll = new CheckBox
        {
            Content = Localization.T("Auto-scroll"), IsChecked = true,
            MinHeight = 30, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(autoScroll, Localization.T("Auto-scroll"));
        ToolTipService.SetToolTip(autoScroll, Localization.T("Auto-scroll help"));
        AutomationProperties.SetHelpText(autoScroll, Localization.T("Auto-scroll help"));
        toolbar.Children.Add(autoScroll);

        copy = new Button { MinHeight = 30, Padding = new Thickness(9, 3, 9, 3) };
        VisualTheme.Secondary(copy);
        AppIcons.SetButton(copy, AppGlyph.Copy, Localization.T("Copy log"), null, AppIcons.SizeSmall);
        AutomationProperties.SetName(copy, Localization.T("Copy log"));
        ToolTipService.SetToolTip(copy, Localization.T("Copy the filtered log to the clipboard."));
        AutomationProperties.SetHelpText(copy, Localization.T("Copy the filtered log to the clipboard."));
        toolbar.Children.Add(copy);

        export = new Button { MinHeight = 30, Padding = new Thickness(9, 3, 9, 3) };
        VisualTheme.Secondary(export);
        AppIcons.SetButton(export, AppGlyph.Export, Localization.T("Export log"), null, AppIcons.SizeSmall);
        AutomationProperties.SetName(export, Localization.T("Export log"));
        ToolTipService.SetToolTip(export, Localization.T("Save the complete filtered log to a text file."));
        AutomationProperties.SetHelpText(export, Localization.T("Save the complete filtered log to a text file."));
        toolbar.Children.Add(export);
        Grid.SetRow(toolbar, 1);
        headerGrid.Children.Add(toolbar);
        headerGrid.SizeChanged += (_, _) =>
            caption.Visibility = headerGrid.ActualWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
        Children.Add(headerGrid);

        output = new RichTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            Padding = new Thickness(10, 7, 10, 7)
        };
        AutomationProperties.SetName(output, Localization.T("Activity log content"));
        scroller = new ScrollViewer
        {
            Content = output, Background = VisualTheme.Inset,
            BorderBrush = VisualTheme.Outline, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollMode = ScrollMode.Auto,
            MinHeight = 96,
            Height = panelHeight
        };
        Grid.SetRow(scroller, 1);
        scroller.Margin = new Thickness(0, 6, 0, 0);
        Children.Add(scroller);

        filter.SelectionChanged += (_, _) =>
        {
            if (applyingPreferences) return;
            Refresh(true);
            PreferencesChanged?.Invoke();
        };
        autoScroll.Checked += (_, _) => OnAutoScrollToggled(true);
        autoScroll.Unchecked += (_, _) => OnAutoScrollToggled(false);
        copy.Click += async (_, _) => await CopyAsync();
        export.Click += async (_, _) => await ExportAsync();

        source.EntryAdded += Invalidate;
        SetMaximizedState(false);
        UpdateCaption();
        Refresh(true);
    }

    void OnAutoScrollToggled(bool enabled)
    {
        if (applyingPreferences || closed) return;
        if (enabled)
        {
            Refresh(false);
            ScrollToLatest();
        }
        PreferencesChanged?.Invoke();
    }

    public int VisibleCount => rendered;
    public double PanelHeight => panelHeight;
    public bool LogVisible => Visibility == Visibility.Visible && scroller.ActualHeight > 0;
    public string LastExportPath => lastExportPath;
    public Button CopyButton => copy;
    public Button ExportButton => export;
    public Button MaximizeButton => maximize;
    public ComboBox FilterControl => filter;
    public CheckBox AutoScrollControl => autoScroll;
    public ScrollViewer LogScroller => scroller;
    public string FilterKey => filter.SelectedItem as string ?? "All";
    public string TitleText => titleLabel.Text;
    public bool IsMaximized => maximized;
    public bool FillMode => fill;
    public bool IsAutoScrollEnabled => autoScroll.IsChecked == true;
    public double VerticalOffsetForTest => scroller.VerticalOffset;
    public double ScrollableHeightForTest => scroller.ScrollableHeight;
    public bool IsAtBottomForTest =>
        scroller.ScrollableHeight <= 0 || scroller.ScrollableHeight - scroller.VerticalOffset <= 6.0;

    public void SetMaximizedState(bool value)
    {
        maximized = value;
        string label = Localization.T(maximized ? "Restore log" : "Maximize log");
        AppIcons.SetButton(maximize, maximized ? AppGlyph.Restore : AppGlyph.Maximize, label,
            null, AppIcons.SizeSmall);
        AutomationProperties.SetName(maximize, label);
        ToolTipService.SetToolTip(maximize, Localization.T("Maximize or restore the activity log panel."));
        AutomationProperties.SetHelpText(maximize, Localization.T("Maximize or restore the activity log panel."));
    }

    public void SetFill(bool fillMode)
    {
        fill = fillMode;
        if (fill)
        {
            scroller.Height = double.NaN;
            scroller.MinHeight = 96;
            scroller.VerticalAlignment = VerticalAlignment.Stretch;
            scroller.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        else
        {
            scroller.VerticalAlignment = VerticalAlignment.Top;
            SetHeight(panelHeight);
        }
    }

    public void ApplyPreferences(string filterKey, bool autoScrollValue, double height)
    {
        applyingPreferences = true;
        try
        {
            int index = 0;
            var items = filter.ItemsSource as string[] ?? Array.Empty<string>();
            for (int i = 0; i < items.Length; i++)
                if (string.Equals(items[i], filterKey, StringComparison.OrdinalIgnoreCase)) index = i;
            filter.SelectedIndex = index;
            autoScroll.IsChecked = autoScrollValue;
            if (height > 0) SetHeight(height);
        }
        finally { applyingPreferences = false; }
        lastFilter = "";
        Refresh(true);
        if (autoScroll.IsChecked == true) ScrollToLatest();
    }

    public void SetHeight(double height)
    {
        panelHeight = Math.Clamp(height, 110, 620);
        if (!fill) scroller.Height = panelHeight;
        scroller.MinHeight = 96;
    }

    public void UpdateCaption()
    {
        if (source.WriterFailed || source.FilePath.Length == 0)
        {
            caption.Text = "· " + (Localization.IsPortuguese
                ? "registro em arquivo indisponível" : "file log unavailable")
                + (source.WriterError.Length > 0 ? " (" + source.WriterError + ")" : "");
            return;
        }
        caption.Text = "· " + Localization.T("complete file log")
            + " · " + Path.GetFileName(source.FilePath);
    }

    public void RefreshLanguage()
    {
        titleLabel.Text = Localization.T("Activity log");
        AppIcons.SetButton(copy, AppGlyph.Copy, Localization.T("Copy log"), null, AppIcons.SizeSmall);
        AppIcons.SetButton(export, AppGlyph.Export, Localization.T("Export log"), null, AppIcons.SizeSmall);
        autoScroll.Content = Localization.T("Auto-scroll");
        AutomationProperties.SetName(copy, Localization.T("Copy log"));
        AutomationProperties.SetName(export, Localization.T("Export log"));
        AutomationProperties.SetName(autoScroll, Localization.T("Auto-scroll"));
        AutomationProperties.SetName(filter, Localization.T("Log severity filter"));
        AutomationProperties.SetName(output, Localization.T("Activity log content"));
        ToolTipService.SetToolTip(autoScroll, Localization.T("Auto-scroll help"));
        AutomationProperties.SetHelpText(autoScroll, Localization.T("Auto-scroll help"));
        SetMaximizedState(maximized);
        UpdateCaption();
        Refresh(true);
    }

    /// <summary>Thread-safe coalesced refresh request; no idle polling timer.</summary>
    public void Invalidate()
    {
        if (closed) return;
        if (Interlocked.Exchange(ref refreshScheduled, 1) != 0) return;
        if (!DispatcherQueue.TryEnqueue(() =>
            {
                Interlocked.Exchange(ref refreshScheduled, 0);
                if (!closed) Refresh(false);
            }))
            Interlocked.Exchange(ref refreshScheduled, 0);
    }

    public void ScrollToLatest()
    {
        if (closed) return;
        try
        {
            scroller.UpdateLayout();
            scroller.ChangeView(null, scroller.ScrollableHeight, null, true);
        }
        catch (Exception) { }
        DispatcherQueue.TryEnqueue(() =>
        {
            if (closed || autoScroll.IsChecked != true) return;
            try
            {
                scroller.UpdateLayout();
                scroller.ChangeView(null, scroller.ScrollableHeight, null, true);
            }
            catch (Exception) { }
        });
    }

    public void Refresh(bool force = false)
    {
        if (closed) return;
        string key = FilterKey;
        bool filterChanged = key != lastFilter;
        long latest = source.LastSequence;
        if (!force && !filterChanged && latest == lastSequence)
            return;
        double offsetBefore = scroller.VerticalOffset;
        bool auto = autoScroll.IsChecked == true;
        var entries = source.Snapshot(key, ActivityLog.VisibleCapacity);
        bool fullWindow = !force && !filterChanged
            && rendered == ActivityLog.VisibleCapacity && entries.Count == ActivityLog.VisibleCapacity
            && lastRenderedSequence > 0 && entries[0].Sequence <= lastRenderedSequence;
        if (fullWindow)
        {
            // Sliding window: drop only the oldest blocks and append new entries
            // instead of recreating all 600 XAML paragraphs on every log line.
            int retained = 0;
            while (retained < entries.Count && entries[retained].Sequence <= lastRenderedSequence)
                retained++;
            int drop = rendered - retained;
            if (retained > 0 && drop >= 0)
            {
                for (int i = 0; i < drop && output.Blocks.Count > 0; i++)
                    output.Blocks.RemoveAt(0);
                rendered = retained;
                firstRenderedSequence = entries[0].Sequence;
                lastRenderedSequence = entries[retained - 1].Sequence;
                for (int i = retained; i < entries.Count; i++)
                {
                    AppendParagraph(entries[i]);
                    rendered++;
                }
            }
            else
            {
                output.Blocks.Clear();
                rendered = 0;
                lastRenderedSequence = 0;
                lastRenderedStage = "";
                lastRenderedContext = "";
                firstRenderedSequence = entries.Count > 0 ? entries[0].Sequence : 0;
                foreach (var entry in entries)
                {
                    AppendParagraph(entry);
                    rendered++;
                }
            }
        }
        else
        {
            bool rebuild = force || filterChanged || entries.Count < rendered
                || (rendered > 0 && entries.Count > 0 && entries[0].Sequence != firstRenderedSequence);
            if (rebuild)
            {
                output.Blocks.Clear();
                rendered = 0;
                lastRenderedSequence = 0;
                lastRenderedStage = "";
                lastRenderedContext = "";
                firstRenderedSequence = entries.Count > 0 ? entries[0].Sequence : 0;
            }
            else if (rendered == 0 && entries.Count > 0)
            {
                firstRenderedSequence = entries[0].Sequence;
            }

            foreach (var entry in entries)
            {
                if (entry.Sequence <= lastRenderedSequence) continue;
                AppendParagraph(entry);
                rendered++;
            }
            if (rendered > ActivityLog.VisibleCapacity)
            {
                var keep = entries.TakeLast(ActivityLog.VisibleCapacity).ToList();
                output.Blocks.Clear();
                rendered = 0;
                lastRenderedSequence = 0;
                lastRenderedStage = "";
                lastRenderedContext = "";
                firstRenderedSequence = keep.Count > 0 ? keep[0].Sequence : 0;
                foreach (var entry in keep)
                {
                    AppendParagraph(entry);
                    rendered++;
                }
            }
        }
        lastFilter = key;
        lastSequence = latest;
        UpdateCaption();
        if (auto)
        {
            ScrollToLatest();
        }
        else if (offsetBefore > 0.5)
        {
            // Respect the reading position while auto-scroll is off.
            DispatcherQueue.TryEnqueue(() =>
            {
                if (closed || autoScroll.IsChecked == true) return;
                try { scroller.ChangeView(null, Math.Min(offsetBefore, scroller.ScrollableHeight), null, true); }
                catch (Exception) { }
            });
        }
    }

    void AppendParagraph(ActivityEntry entry)
    {
        bool entryChanged = lastRenderedContext.Length > 0 && entry.Context != lastRenderedContext;
        bool stageChanged = lastRenderedStage.Length > 0 && entry.Stage != lastRenderedStage;
        var paragraph = new Paragraph { LineHeight = 16.5 };
        if (entryChanged || stageChanged)
            paragraph.Margin = new Thickness(0, entryChanged ? 6 : 2, 0, 0);

        var time = new Run
        {
            Text = entry.Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  ",
            FontSize = 10.5,
            Foreground = VisualTheme.Muted
        };
        paragraph.Inlines.Add(time);
        var severity = new Run
        {
            Text = "[" + ActivityLog.Tag(entry.Severity) + "] ",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = SeverityBrush(entry.Severity)
        };
        paragraph.Inlines.Add(severity);
        if (entry.Stage.Length > 0)
        {
            string stage = ActivityLog.StageTag(entry.Stage);
            if (stage.Length > 0)
            {
                paragraph.Inlines.Add(new Run
                {
                    Text = "[" + stage + "] ",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = VisualTheme.Muted
                });
            }
        }
        var message = new Run
        {
            Text = entry.Text,
            Foreground = SeverityBrush(entry.Severity),
            FontWeight = entry.Severity is LogSeverity.Error or LogSeverity.Warning
                ? FontWeights.SemiBold : FontWeights.Normal
        };
        paragraph.Inlines.Add(message);
        if (entry.Context.Length > 0)
        {
            var context = new Run
            {
                Text = "  ·  " + entry.Context,
                FontSize = 10.5,
                Foreground = VisualTheme.Muted
            };
            paragraph.Inlines.Add(context);
        }
        output.Blocks.Add(paragraph);
        lastRenderedSequence = entry.Sequence;
        lastRenderedStage = entry.Stage;
        lastRenderedContext = entry.Context;
    }

    static SolidColorBrush SeverityBrush(LogSeverity severity) => severity switch
    {
        LogSeverity.Error => VisualTheme.DangerText,
        LogSeverity.Warning => VisualTheme.Warning,
        LogSeverity.Success => VisualTheme.Success,
        LogSeverity.Step => VisualTheme.Accent,
        _ => VisualTheme.Ink
    };

    public static Windows.UI.Color SeverityColorForTest(LogSeverity severity) => SeverityBrush(severity).Color;
    public static string StageTagForTest(string stage) => ActivityLog.StageTag(stage);

    public string ReadVisibleText()
    {
        var builder = new StringBuilder();
        foreach (var block in output.Blocks.OfType<Paragraph>())
        {
            foreach (var run in block.Inlines.OfType<Run>()) builder.Append(run.Text);
            builder.AppendLine();
        }
        return builder.ToString();
    }

    async Task CopyAsync()
    {
        try
        {
            string text = await Task.Run(() => source.ExportText(FilterKey));
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            source.Add("Warning: copy log failed: " + ex.Message, LogSeverity.Warning);
        }
    }

    async Task ExportAsync()
    {
        try
        {
            var picker = new FileSavePicker
            {
                SuggestedFileName = "discforge-activity-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            };
            picker.FileTypeChoices.Add("Log", new List<string> { ".txt" });
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(owner));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            string path = file.Path;
            await Task.Run(() => File.WriteAllText(path, source.ExportText(FilterKey),
                new UTF8Encoding(false)));
            lastExportPath = path;
        }
        catch (Exception ex)
        {
            source.Add("Warning: export log failed: " + ex.Message, LogSeverity.Warning);
        }
    }

    public bool ExportToForTest(string path)
    {
        bool ok = source.ExportTo(path, FilterKey);
        if (ok) lastExportPath = path;
        return ok;
    }

    public void Close()
    {
        closed = true;
        source.EntryAdded -= Invalidate;
    }
}
