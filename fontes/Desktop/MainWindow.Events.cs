using Microsoft.UI.Xaml.Automation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

sealed partial class MainWindow
{
    void ConnectEvents()
    {
        start.Click += async (_, _) => await StartAsync();
        stop.Click += (_, _) => RequestStop();
        stopNow.Click += (_, _) => RequestStopNow();
        openOutput.Click += (_, _) => OpenOutputFolder();
        retryFailed.Click += async (_, _) => await StartRetryFailedAsync();
        browseInput.Click += async (_, _) => await PickFolderAsync(input);
        browseOutput.Click += async (_, _) => await PickFolderAsync(output);
        selectFolderButton.Click += async (_, _) => await PickFolderAsync(input);
        selectFilesButton.Click += async (_, _) => await PickFilesAsync();
        refreshQueue.Click += async (_, _) => await AnalyzeQueueAsync();
        input.TextChanged += (_, _) =>
        {
            if (suppressInputEvents || loadingPreferences) return;
            if (ignoredProgrammaticInput != null
                && string.Equals(input.Text, ignoredProgrammaticInput, StringComparison.Ordinal))
            {
                ignoredProgrammaticInput = null;
                return;
            }
            ignoredProgrammaticInput = null;
            explicitQueueFiles.Clear();
            explicitDisplayFiles.Clear();
            startupExplicitFiles.Clear();
            explicitSelectionDirty = true;
            FollowInputFolder();
            ScheduleSpaceUpdate();
            openOutput.IsEnabled = !string.IsNullOrWhiteSpace(output.Text);
            ScheduleQueueAnalysis();
        };
        output.TextChanged += (_, _) =>
        {
            if (suppressInputEvents) return;
            ScheduleSpaceUpdate();
            openOutput.IsEnabled = !string.IsNullOrWhiteSpace(output.Text);
        };
        input.LostFocus += (_, _) => { if (!loadingPreferences) SavePreferences(); };
        output.LostFocus += (_, _) => { if (!loadingPreferences) SavePreferences(); };
        chdmanPath.LostFocus += (_, _) =>
        {
            if (loadingPreferences || running) return;
            string requestedPath = chdmanPath.Text.Trim();
            string requestedPreference = SelectedChdmanPreference();
            bool unchanged = string.Equals(requestedPath, stagedChdmanPath ?? "",
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(requestedPreference, stagedChdmanPreference ?? "",
                    StringComparison.OrdinalIgnoreCase);
            SavePreferences();
            if (!unchanged)
                _ = ApplyChdmanSelectionAsync();
        };
        chdmanSelectionCombo.SelectionChanged += (_, _) =>
        {
            if (updatingChdmanSelection || loadingPreferences || running) return;
            if (chdmanSelectionCombo.SelectedIndex < 0) return;
            _ = ApplyChdmanSelectionAsync();
        };
        profileSelector.SelectionChanged += (_, _) => OnProfileSelectionChanged();
        saveProfileButton.Click += async (_, _) => await ShowSaveProfileDialogAsync();
        compressionToggle.Click += (_, _) =>
        {
            if (updatingCompressionToggle) return;
            ToggleCompressionOptions();
        };
        confirmDelete.Click += (_, _) => ConfirmDeleteOption();
        cancelDelete.Click += (_, _) => CancelDeleteOption();
        language.SelectionChanged += async (_, _) =>
        {
            if (running || loadingPreferences) return;
            bool portuguese = language.SelectedIndex == 1;
            if (Localization.IsPortuguese == portuguese) return;
            Localization.SetLanguage(portuguese ? "pt-BR" : "en");
            int keep = currentPage;
            RebuildNavigation(keep);
            SavePreferences();
            await Task.CompletedTask;
        };
        extractionLimitCombo.SelectionChanged += (_, _) =>
        {
            if (running || loadingPreferences || updatingExtractionLimitItems) return;
            if (extractionLimitCombo.SelectedIndex < 0) return;
            string limitError = ExtractionMemoryPolicy.ValidateManual(
                SelectedExtractionLimitMiB(), MachineInfo.TotalPhysicalMemoryBytes);
            if (limitError.Length > 0)
            {
                extractionLimitCombo.SelectedIndex = 0;
                activityLog?.Add(Localization.IsPortuguese
                    ? "Preferências: limite de memória de extração indisponível nesta máquina; automático restaurado."
                    : "Preferences: extraction memory limit not usable on this machine; automatic restored.",
                    LogSeverity.Warning);
                logPanel?.Invalidate();
                return;
            }
            SavePreferences();
            ExtractionMemoryPolicy.ApplyAtStartup(SelectedExtractionLimitMiB());
        };
        resetDefaults.Click += (_, _) => RestoreDefaults();
        delete.Checked += (_, _) => OnDeleteCheckboxChanged();
        delete.Unchecked += (_, _) => OnDeleteCheckboxChanged();
        saveCover.Checked += (_, _) => { if (!loadingPreferences) { UpdateOnlineOptionAvailability(!running); SavePreferences(); } };
        saveCover.Unchecked += (_, _) => { if (!loadingPreferences) { UpdateOnlineOptionAvailability(!running); SavePreferences(); } };
        autoIdentify.Checked += (_, _) => OnOnlineOptionChanged();
        autoIdentify.Unchecked += (_, _) => OnOnlineOptionChanged();
        loadCovers.Checked += (_, _) => OnOnlineOptionChanged();
        loadCovers.Unchecked += (_, _) => OnOnlineOptionChanged();
        online.Checked += (_, _) => OnOnlineOptionChanged();
        online.Unchecked += (_, _) => OnOnlineOptionChanged();
        manualPlatform.SelectionChanged += (_, _) => OnManualChanged();
        manualMedia.SelectionChanged += (_, _) => OnManualChanged();
        manualVersion.SelectionChanged += (_, _) => OnManualChanged();
        manualThreadsAuto.Checked += (_, _) => OnPerformanceChanged();
        manualThreadsAuto.Unchecked += (_, _) => OnPerformanceChanged();
        threads.ValueChanged += (_, _) => OnPerformanceChanged();
        cdHunk.ValueChanged += (_, _) => OnManualChanged();
        dvdHunk.ValueChanged += (_, _) => OnManualChanged();
        queueList.SelectionChanged += (_, _) =>
        {
            if (suppressQueueSelection) return;
            selectedQueueItem = queueList.SelectedItem is ListViewItem item && item.Tag is QueueItem qi
                ? qi : null;
            if (selectedQueueItem == null && queueItems.Count > 0)
                selectedQueueItem = queueItems[0];
            UpdateSelectedGame();
            UpdateProfileUi();
            UpdateCompatibility();
        };
        dropZone.DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                try { e.DragUIOverride.Caption = Localization.T("Drop files or folders"); } catch (Exception) { }
                dropZone.BorderBrush = VisualTheme.Accent;
            }
        };
        dropZone.DragLeave += (_, _) => dropZone.BorderBrush = VisualTheme.Outline;
        dropZone.Drop += async (_, e) => await HandleDropAsync(e);
        AppWindow.Closing += (window, args) => { args.Cancel = HandleClosingRequest(); };
        Closed += (_, _) =>
        {
            closed = true;
            try { SavePreferences(); } catch (Exception) { }
            timer.Stop();
            analysisDebounce?.Stop();
            try { analysisCancel?.Cancel(); } catch (Exception) { }
            analysisGeneration++;
            CancelSelectionProbe();
            if (coverViewer != null) { try { coverViewer.Close(); } catch (Exception) { } coverViewer = null; }
            coverStore.Clear();
            logPanel?.Close();
            activityLog?.Close();
            performance.Dispose();
            telemetry.Dispose();
            game.Dispose();
            OnlineServices.Shutdown();
            WriteP13CloseReport();
            WriteP162CloseReport();
        };
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += async (_, _) => await RefreshTelemetry();
        timer.Start();
    }

    void dropZone_DragOverProxy(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            try { e.DragUIOverride.Caption = Localization.T("Drop files or folders"); } catch (Exception) { }
            dropZone.BorderBrush = VisualTheme.Accent;
        }
    }

    async void filesCard_DropProxy(object sender, DragEventArgs e)
    {
        await HandleDropAsync(e);
    }

    void filesCard_DragLeaveProxy(object sender, DragEventArgs e) =>
        dropZone.BorderBrush = VisualTheme.Outline;

    async Task HandleDropAsync(DragEventArgs e)
    {
        if (running) return;
        try
        {
            dropZone.BorderBrush = VisualTheme.Outline;
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var items = await e.DataView.GetStorageItemsAsync();
            if (items == null || items.Count == 0) return;
            var folder = items.OfType<StorageFolder>().FirstOrDefault();
            if (folder != null)
            {
                await SetInputFolderAsync(folder.Path, true);
                return;
            }
            var files = items.OfType<StorageFile>().Select(f => f.Path).ToList();
            if (files.Count > 0) await SetExplicitFilesAsync(files);
        }
        catch (Exception ex)
        {
            activityLog.Add("Error reading dropped items: " + ex.Message, LogSeverity.Error);
            logPanel?.Invalidate();
        }
    }

    async Task PickFolderAsync(TextBox target)
    {
        try
        {
            var picker = new FolderPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;
            if (ReferenceEquals(target, input))
                await SetInputFolderAsync(folder.Path, true);
            else
            {
                suppressInputEvents = true;
                output.Text = folder.Path;
                suppressInputEvents = false;
                UpdateSpace();
                openOutput.IsEnabled = true;
                SavePreferences();
            }
        }
        catch (Exception ex)
        {
            activityLog.Add("Browse folder: " + ex.Message, LogSeverity.Error);
            logPanel?.Invalidate();
        }
    }

    async Task PickFilesAsync()
    {
        try
        {
            var picker = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add("*");
            var picked = await picker.PickMultipleFilesAsync();
            if (picked == null || picked.Count == 0) return;
            await SetExplicitFilesAsync(picked.Select(f => f.Path).ToList());
        }
        catch (Exception ex)
        {
            activityLog.Add("Browse files: " + ex.Message, LogSeverity.Error);
            logPanel?.Invalidate();
        }
    }

    void SetInputTextProgrammatic(string value)
    {
        value ??= "";
        if (string.Equals(input.Text, value, StringComparison.Ordinal)) return;
        ignoredProgrammaticInput = value;
        input.Text = value;
    }

    async Task SetInputFolderAsync(string path, bool analyze)
    {
        if (running) return;
        suppressInputEvents = true;
        try
        {
            explicitQueueFiles.Clear();
            explicitDisplayFiles.Clear();
            startupExplicitFiles.Clear();
            explicitSelectionDirty = true;
            SetInputTextProgrammatic(path);
            FollowInputFolder();
            UpdateSpace();
            openOutput.IsEnabled = !string.IsNullOrWhiteSpace(output.Text);
            pathNotice.IsOpen = false;
        }
        finally { suppressInputEvents = false; }
        if (!loadingPreferences) SavePreferences();
        if (analyze) await AnalyzeQueueAsync();
    }

    async Task SetExplicitFilesAsync(List<string> files)
    {
        if (running || files.Count == 0) return;
        suppressInputEvents = true;
        try
        {
            explicitDisplayFiles.Clear();
            explicitDisplayFiles.AddRange(files);
            explicitQueueFiles.Clear();
            startupExplicitFiles.Clear();
            explicitSelectionDirty = true;
            string dir = Path.GetDirectoryName(files[0]) ?? "";
            if (!string.IsNullOrWhiteSpace(dir)) SetInputTextProgrammatic(dir);
            FollowInputFolder();
            UpdateSpace();
            openOutput.IsEnabled = !string.IsNullOrWhiteSpace(output.Text);
            pathNotice.IsOpen = false;
        }
        finally { suppressInputEvents = false; }
        if (!loadingPreferences) SavePreferences();
        await AnalyzeQueueAsync();
    }

    void ScheduleQueueAnalysis()
    {
        if (running) return;
        analysisPending = true;
        // Invalidate/cancel any in-flight analysis for the previous input so it cannot
        // commit a stale queue, keep running helper processes or re-enable Start during
        // the debounce window.
        analysisGeneration++;
        try { analysisCancel?.Cancel(); } catch (Exception) { }
        UpdateStartEnabled();
        UpdateRetryButton();
        RefreshApplicationStatus(true);
        UpdateApplicationIdleState();
        analysisDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        analysisDebounce.Stop();
        analysisDebounce.Tick -= AnalysisDebounceTick;
        analysisDebounce.Tick += AnalysisDebounceTick;
        analysisDebounce.Start();
    }

    async void AnalysisDebounceTick(object sender, object e)
    {
        analysisDebounce?.Stop();
        if (running)
        {
            if (analysisPending)
            {
                analysisPending = false;
                UpdateStartEnabled();
                UpdateRetryButton();
            }
            return;
        }
        await AnalyzeQueueAsync();
    }

    // P1.4: restore the previous folder (or persisted explicit files) queue
    // automatically in background without auto-starting conversion.
    void StartStartupQueueRestore()
    {
        if (startupFresh || closeInProgress || closed) return;
        var saved = (preferences.ExplicitFiles ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        startupExplicitFiles.Clear();
        startupExplicitFiles.AddRange(saved);
        if (saved.Count > 0)
        {
            startupQueueTask = RestoreExplicitStartupAfterPreparationAsync(
                saved.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            return;
        }
        string root = input.Text.Trim();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
        logPanel?.Invalidate();
        startupAutoRestoreStarted = true;
        startupQueueTask = AnalyzeQueueAsync(true);
    }

    async Task RestoreExplicitStartupAfterPreparationAsync(List<string> saved)
    {
        if (runtimePreparationTask != null)
        {
            try { await runtimePreparationTask.ConfigureAwait(true); } catch (Exception) { }
        }
        if (closed || closeInProgress) return;
        await RestoreExplicitStartupAsync(saved).ConfigureAwait(true);
    }

    async Task RestoreExplicitStartupAsync(List<string> saved)
    {
        int startGeneration = analysisGeneration;
        bool startDirty = explicitSelectionDirty;
        var existing = await Task.Run(() =>
        {
            var found = new List<string>();
            foreach (string path in saved)
            {
                try
                {
                    if (File.Exists(path)) found.Add(Path.GetFullPath(path));
                }
                catch (Exception) { }
            }
            return found;
        }).ConfigureAwait(true);
        if (closed || explicitSelectionDirty != startDirty
            || analysisGeneration != startGeneration) return;
        explicitDisplayFiles.Clear();
        if (existing.Count > 0)
        {
            explicitDisplayFiles.AddRange(existing);
            explicitQueueFiles.Clear();
            logPanel?.Invalidate();
            startupAutoRestoreStarted = true;
            await AnalyzeQueueAsync(true);
        }
        else
        {
            // Explicit selection takes precedence: all files unavailable must not
            // fall back to scanning the whole saved folder; prefs stay preserved.
            logPanel?.Invalidate();
        }
    }

    async Task AnalyzeQueueAsync(bool startupRestore = false)
    {
        if (running) return;
        analysisDebounce?.Stop();
        analysisPending = true;
        UpdateStartEnabled();
        UpdateRetryButton();
        RefreshApplicationStatus(true);
        UpdateApplicationIdleState();
        int generation = ++analysisGeneration;
        CancelSelectionProbe();
        try { analysisCancel?.Cancel(); } catch (Exception) { }
        var cancel = new CancellationTokenSource();
        analysisCancel = cancel;
        CancellationToken token = cancel.Token;
        string root = input.Text.Trim();
        string dest = output.Text.Trim();
        string temp = string.IsNullOrWhiteSpace(root) ? "" : Path.Combine(root, "temp");
        var displayFiles = explicitDisplayFiles.ToList();
        string priorityPath = selectedQueueItem?.Path
            ?? (displayFiles.Count > 0 ? displayFiles[0] : "");
        queueSummary.Text = Localization.T("Analyzing queue…");
        queueEmpty.Visibility = Visibility.Collapsed;
        activity = Localization.T("Analyzing");
        List<QueueItem> analyzed = new();
        List<string> canonical = null;
        string analysisError = "";
        QueueAnalysisOutcome outcome = null;
        Task work = null;
        try
        {
            if (!runtimePrepared && runtimePreparationTask != null)
            {
                try { await runtimePreparationTask.ConfigureAwait(true); } catch (Exception) { }
                if (closed) return;
                if (generation != analysisGeneration) return;
                token.ThrowIfCancellationRequested();
            }
            // A superseded scan/probe must fully stop before a new one starts so two
            // content reads or chdman info helpers never overlap.
            Task previousWork = analysisWorkTask;
            if (previousWork != null)
            {
                try { await previousWork.ConfigureAwait(true); } catch (Exception) { }
                if (closed) return;
                if (generation != analysisGeneration) return;
            }
            Task previousProbe = selectionProbeTask;
            if (previousProbe != null)
            {
                try { await previousProbe.ConfigureAwait(true); } catch (Exception) { }
                if (closed) return;
                if (generation != analysisGeneration) return;
            }
            try
            {
                Task<QueueAnalysisOutcome> scan = Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    if (displayFiles.Count > 0)
                        return IncrementalQueueAnalyzer.AnalyzeFiles(displayFiles, dest, temp, analysisIndex,
                            priorityPath, startupRestore,
                            ev => QueueAnalysisLog(ev, generation), token);
                    if (Directory.Exists(root))
                        return IncrementalQueueAnalyzer.AnalyzeFolder(root, dest, temp, analysisIndex,
                            priorityPath, startupRestore,
                            ev => QueueAnalysisLog(ev, generation), token);
                    return new QueueAnalysisOutcome();
                }, token);
                work = scan;
                analysisWorkTask = scan;
                outcome = await scan;
                analyzed = outcome.Items;
                canonical = displayFiles.Count > 0 ? outcome.Canonical : null;
            }
            catch (OperationCanceledException)
            {
                if (!closed && generation == analysisGeneration)
                {
                    analysisPending = false;
                    activityLog.Add(Localization.T("Analysis cancelled."), LogSeverity.Warning);
                    logPanel?.Invalidate();
                    UpdateStartEnabled();
                    UpdateRetryButton();
                    RefreshApplicationStatus(true);
                    UpdateApplicationIdleState();
                }
                return;
            }
            catch (Exception ex)
            {
                analyzed = new List<QueueItem>();
                analysisError = ex.Message;
            }
            if (closed)
            {
                if (generation == analysisGeneration)
                {
                    analysisPending = false;
                    if (ReferenceEquals(analysisCancel, cancel)) analysisCancel = null;
                }
                return;
            }
            if (generation != analysisGeneration)
                return; // a newer analysis owns analysisPending and the summary label
            if (running)
            {
                analysisPending = false;
                UpdateQueueUi();
                UpdateStartEnabled();
                UpdateRetryButton();
                return;
            }
            analysisPending = false;
            if (analysisError.Length > 0)
            {
                activityLog.Add(Localization.T("Queue analysis failed: ") + analysisError, LogSeverity.Error);
                logPanel?.Invalidate();
            }
            else if (outcome != null)
            {
                try
                {
                    // Commit is a no-op/write-free on pure reuse; it also rewrites a
                    // recovered/version-reset index even when the queue is empty.
                    if (analysisIndex.Commit(outcome.CompletedEntries, outcome.RemovedPaths))
                        activityLog.Add(Localization.T("Analysis index updated."), LogSeverity.Info);
                }
                catch (Exception ex)
                {
                    activityLog.Add(Localization.T("Analysis index save failed: ") + ex.Message,
                        LogSeverity.Warning);
                }
            }
            queueItems.Clear();
            if (canonical != null)
            {
                explicitQueueFiles.Clear();
                explicitQueueFiles.AddRange(canonical);
            }
            lock (retryTrackLock) failedQueuePaths.Clear();
            SetActiveRunPaths(null);
            UpdateRetryButton();
            queueItems.AddRange(analyzed);
            // Keep the last manual queue selection when possible.
            string previous = selectedQueueItem == null ? "" : selectedQueueItem.Path;
            selectedQueueItem = queueItems.FirstOrDefault(i =>
                string.Equals(i.Path, previous, StringComparison.OrdinalIgnoreCase)) ?? queueItems.FirstOrDefault();
            queuedTotalSize = queueItems.Sum(i => i.Size);
            BuildQueueVisuals();
            UpdateQueueUi();
            if (analysisError.Length == 0)
            {
                activityLog.Add(Localization.T("Analysis completed."), LogSeverity.Success);
                logPanel?.Invalidate();
            }
            UpdateSelectedGame();
            if (!profileUserChosen && queueItems.Count > 0)
            {
                var suggestion = EncoderProfiles.SuggestProfile(queueItems);
                if (suggestion != selectedProfile)
                    selectedProfile = suggestion;
            }
            UpdateProfileUi();
            UpdateCompatibility();
            if (queueItems.Count > 0)
                activityLog.Add(Localization.T("Queue analyzed: ") + queueItems.Count + " "
                    + Localization.T(queueItems.Count == 1 ? "item" : "items") + ", "
                    + queueItems.Count(i => i.Valid) + " " + Localization.T("valid"), LogSeverity.Step);
            RefreshApplicationStatus();
            UpdateApplicationIdleState();
            logPanel?.Invalidate();
        }
        finally
        {
            try { cancel.Dispose(); } catch (Exception) { }
            if (ReferenceEquals(analysisCancel, cancel)) analysisCancel = null;
            if (work != null && ReferenceEquals(analysisWorkTask, work)) analysisWorkTask = null;
        }
    }

    void BuildQueueVisuals()
    {
        suppressQueueSelection = true;
        try
        {
            queueList.Items.Clear();
            int shown = 0;
            foreach (var item in queueItems)
            {
                if (shown++ >= 300) break;
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var statusGlyph = AppIcons.Create(item.Valid ? AppGlyph.Success : AppGlyph.Warning,
                    AppIcons.SizeSmall, item.Valid ? VisualTheme.Success : VisualTheme.Warning);
                statusGlyph.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(statusGlyph);
                var text = new StackPanel { Spacing = 1 };
                string meta = (item.System.Length > 0 ? item.System : "—") + " · "
                    + (item.Media.Length > 0 ? item.Media : "—") + " · " + item.Format + " · "
                    + QueueAnalyzer.FormatSize(item.Size);
                if (!item.Valid) meta += " · " + Localization.T(item.DetailKey);
                text.Children.Add(VisualTheme.Text(item.Name, 12, true));
                var metaBlock = VisualTheme.Meta(meta);
                metaBlock.TextWrapping = TextWrapping.Wrap;
                text.Children.Add(metaBlock);
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                var lvi = new ListViewItem
                {
                    Content = row, Tag = item, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(8, 5, 8, 5), MinHeight = 42
                };
                ToolTipService.SetToolTip(lvi, item.DetailKey + (item.Path.Length > 0 ? "\n" + item.Path : ""));
                AutomationProperties.SetName(lvi, item.Name + ", " + item.System + " " + item.Media + ", "
                    + (item.Valid ? Localization.T("valid") : Localization.T("invalid") + ": " + Localization.T(item.DetailKey)));
                queueList.Items.Add(lvi);
                if (ReferenceEquals(item, selectedQueueItem)) queueList.SelectedItem = lvi;
            }
            if (queueItems.Count == 0) queueList.SelectedItem = null;
        }
        finally { suppressQueueSelection = false; }
    }

    void UpdateQueueUi()
    {
        int invalid = queueItems.Count(i => !i.Valid);
        queueSummary.Text = Localization.T("Queue") + " · " + queueItems.Count
            + (queueItems.Count == 1 ? " " + Localization.T("item") : " " + Localization.T("items"))
            + " · " + QueueAnalyzer.FormatSize(queuedTotalSize)
            + (invalid > 0 ? " · " + invalid + " " + Localization.T("invalid") : "");
        queueEmpty.Text = Localization.T("No files in the queue.");
        queueEmpty.Visibility = queueItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        queueList.Visibility = queueItems.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        queueHeader.Text = Localization.T("Queue: ") + queueItems.Count + " "
            + (queueItems.Count == 1 ? Localization.T("file") : Localization.T("files"));
        UpdateHeaderStatus();
    }

    GameLookupPolicy CurrentLookupPolicy(bool allowAuto = true) => new(
        allowAuto && autoIdentify.IsChecked == true, online.IsChecked == true, loadCovers.IsChecked == true);

    void OpenOutputFolder()
    {
        try
        {
            string path = output.Text.Trim();
            if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else
            {
                activityLog.Add("Open destination: folder does not exist: " + path, LogSeverity.Warning);
                logPanel?.Invalidate();
            }
        }
        catch (Exception ex)
        {
            activityLog.Add("Open destination: " + ex.Message, LogSeverity.Error);
            logPanel?.Invalidate();
        }
    }

    void OnPerformanceChanged()
    {
        if (loadingPreferences || updatingManualUi) return;
        threads.IsEnabled = !running && manualThreadsAuto.IsChecked != true;
        if (manualThreadsAuto.IsChecked == true)
            threads.Value = Math.Max(1, MachineInfo.LogicalProcessors);
        SavePreferences();
        if (summaryText != null) UpdateSummary();
    }

    void UpdateSpace()
    {
        spaceUpdateGeneration++;
        string text = output.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) { spaceText.Text = Localization.T("Destination space") + ": —"; return; }
        string free = QueueAnalyzer.FreeSpace(text, out long bytes);
        spaceText.Text = Localization.T("Destination space") + ": "
            + (free.Length > 0 ? free + " " + Localization.T("free") : Localization.T("unavailable"));
    }

    void ScheduleSpaceUpdate()
    {
        if (closed) return;
        int generation = ++spaceUpdateGeneration;
        _ = RefreshSpaceDelayedAsync(generation);
    }

    async Task RefreshSpaceDelayedAsync(int generation)
    {
        try
        {
            await Task.Delay(220);
            if (closed || generation != spaceUpdateGeneration) return;
            string text = output.Text.Trim();
            if (text.Length == 0)
            {
                if (generation == spaceUpdateGeneration)
                    spaceText.Text = Localization.T("Destination space") + ": —";
                return;
            }
            string free = await Task.Run(() => QueueAnalyzer.FreeSpace(text, out _));
            if (closed || generation != spaceUpdateGeneration) return;
            spaceText.Text = Localization.T("Destination space") + ": "
                + (free.Length > 0 ? free + " " + Localization.T("free") : Localization.T("unavailable"));
        }
        catch (Exception) { }
    }
}
