sealed partial class MainWindow
{
    bool ApplicationBusy => analysisPending || selectionProbeActive || game?.Busy == true;

    void CancelSelectionProbe()
    {
        selectionProbeGeneration++;
        selectionProbeActive = false;
        var cts = selectionProbeCancel;
        selectionProbeCancel = null;
        if (cts != null)
        {
            try { cts.Cancel(); } catch (Exception) { }
        }
    }

    void OnGameWorkStateChanged()
    {
        RefreshApplicationStatus();
        UpdateApplicationIdleState();
    }

    static bool IsTaskStatusText(string text) =>
        text == Localization.T("Ready to start")
        || text == Localization.T("Analyzing queue…")
        || text == Localization.T("Identifying selected item…")
        || text == Localization.T("Querying online…");

    void RefreshApplicationStatus(bool force = false)
    {
        if (closed || running || status == null) return;
        string next = analysisPending ? Localization.T("Analyzing queue…")
            : selectionProbeActive ? Localization.T("Identifying selected item…")
            : game?.Busy == true ? Localization.T("Querying online…")
            : Localization.T("Ready to start");
        if (!force && !IsTaskStatusText(status.Text)) return;
        if (status.Text != next)
        {
            status.Text = next;
            currentStep.Text = next == Localization.T("Ready to start")
                ? Localization.T("Ready") : next;
        }
        UpdateHeaderStatus();
    }

    void UpdateApplicationIdleState()
    {
        if (closed) return;
        bool busy = ApplicationBusy;
        if (busy)
        {
            workWasActive = true;
            idleLogged = false;
            return;
        }
        if (!workWasActive || idleLogged) return;
        workWasActive = false;
        idleLogged = true;
        AddActivity(Localization.T("Application idle."), LogSeverity.Info);
    }

    string SelectionPlatformHint(QueueItem item)
    {
        if (item?.System is "PS1" or "PS2") return item.System;
        if (selectedProfile is EncoderProfileKind.Ps1Performance or EncoderProfileKind.Ps1Smallest)
            return "PS1";
        if (selectedProfile is EncoderProfileKind.Ps2Performance or EncoderProfileKind.Ps2Smallest)
            return "PS2";
        if (selectedProfile is EncoderProfileKind.Manual or EncoderProfileKind.Custom)
        {
            if (manualPlatform.SelectedItem is "PS1" or "PS2") return (string)manualPlatform.SelectedItem;
        }
        var systems = queueItems.Select(i => i.System)
            .Where(s => s is "PS1" or "PS2").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (systems.Count == 1) return systems[0];
        // Deterministic fallback matching the application default when the archive
        // has no readable header and the queue/profile cannot resolve the platform;
        // not-found/error states still expose Retry/Search by title.
        return "PS2";
    }

    GameInfo BuildGameInfo(QueueItem item)
    {
        string title = !string.IsNullOrWhiteSpace(item.TitleHint)
            ? item.TitleHint : TitleNormalizer.CleanInputTitle(item.Name);
        if (title.Length == 0)
        {
            title = item.Name;
            int dot = title.LastIndexOf('.');
            if (dot > 0) title = title[..dot];
        }
        return new GameInfo
        {
            Title = title,
            Serial = item.Serial,
            OriginalSerial = item.OriginalSerial,
            VolumeLabel = item.VolumeLabel,
            System = SelectionPlatformHint(item),
            Region = item.Region,
            Type = item.Media,
            Status = item.Valid ? "READY" : "INVALID",
            SourceFormat = item.Format,
            SourceSize = item.Size,
            Source = item.Path,
            Image = item.Path,
            CurrentFormat = item.ChdFormat,
            CurrentSize = item.ChdSize,
            Detail = Localization.T(item.DetailKey),
            Detection = item.Detection
        };
    }

    void UpdateSelectedGame()
    {
        try
        {
            CancelSelectionProbe();
            int generation = selectionProbeGeneration;
            if (selectedQueueItem == null)
            {
                if (queueItems.Count == 0) game.Reset();
                return;
            }
            var item = selectedQueueItem;
            var info = BuildGameInfo(item);
            if (item.Kind == "Archive" && item.Valid && !item.Probed)
            {
                // Show local facts immediately; online lookup starts once the bounded
                // archive probe enriches system/serial/media/title without blocking UI.
                var cts = new CancellationTokenSource();
                selectionProbeCancel = cts;
                selectionProbeActive = true;
                Task previousTask = selectionProbeTask;
                _ = game.UpdateAsync(info, info.System != "PS1", CurrentLookupPolicy(false));
                selectionProbeTask = RunSelectionProbeAsync(item, generation, cts, previousTask);
                RefreshApplicationStatus(true);
                UpdateApplicationIdleState();
                return;
            }
            _ = game.UpdateAsync(info, info.System != "PS1", CurrentLookupPolicy());
            RefreshApplicationStatus(true);
            UpdateApplicationIdleState();
        }
        catch (Exception ex)
        {
            CrashReporter.Write("Game facts update failed: " + ex.Message);
        }
    }

    async Task RunSelectionProbeAsync(QueueItem item, int generation, CancellationTokenSource cts,
        Task previousTask)
    {
        try
        {
            // A superseded probe must finish unwinding before a new one starts.
            if (previousTask != null)
            {
                try { await previousTask.ConfigureAwait(true); } catch (Exception) { }
            }
            if (cts.IsCancellationRequested) return;
            await ProbeSelectedItemAsync(item, generation, cts);
        }
        finally
        {
            if (ReferenceEquals(selectionProbeCancel, cts))
            {
                selectionProbeCancel = null;
                selectionProbeActive = false;
            }
            try { cts.Dispose(); } catch (Exception) { }
            if (!closed)
            {
                RefreshApplicationStatus();
                UpdateApplicationIdleState();
            }
        }
    }

    async Task ProbeSelectedItemAsync(QueueItem item, int generation, CancellationTokenSource cts)
    {
        try
        {
            var probe = await Task.Run(() => ArchiveInspector.ProbeSelected(item.Path,
                Path.Combine(Path.GetTempPath(), "discforge-queue-analysis"), cts.Token), cts.Token);
            if (cts.IsCancellationRequested || closed || generation != selectionProbeGeneration
                || !ReferenceEquals(selectedQueueItem, item))
                return;
            item.Probed = true;
            if (!string.IsNullOrWhiteSpace(probe.TitleHint)) item.TitleHint = probe.TitleHint;
            if (probe.RegionHint.Length > 0) item.Region = probe.RegionHint;
            if (probe.System is "PS1" or "PS2") item.System = probe.System;
            if (probe.Media is "CD" or "DVD") item.Media = probe.Media;
            if (SerialNormalizer.IsCanonical(probe.Serial))
            {
                item.Serial = probe.Serial;
                if (!string.IsNullOrWhiteSpace(probe.OriginalSerial)) item.OriginalSerial = probe.OriginalSerial;
            }
            else if (string.IsNullOrEmpty(item.Serial) && SerialNormalizer.IsCanonical(probe.SerialHint))
            {
                item.Serial = probe.SerialHint;
                if (!string.IsNullOrWhiteSpace(probe.OriginalSerialHint))
                    item.OriginalSerial = probe.OriginalSerialHint;
            }
            if (probe.VolumeLabel.Length > 0) item.VolumeLabel = probe.VolumeLabel;
            if (probe.Detection.Length > 0) item.Detection = probe.Detection;
            if (item.System == "PS1" && item.Media == "DVD") item.Media = "CD";
            try { analysisIndex.UpdateFromProbe(item); }
            catch (Exception ex) { CrashReporter.Write("Analysis index probe update: " + ex.Message); }
            UpdateSummary();
            UpdateCompatibility();
            // Force a fresh identity pass so serial or title/platform/region lookup
            // always starts once the probe enriches local facts (including headerless
            // archives whose key would otherwise match the placeholder update).
            await game.UpdateAsync(BuildGameInfo(item), item.System != "PS1", CurrentLookupPolicy(), true);
            RefreshApplicationStatus(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !closed && generation == selectionProbeGeneration
                && ReferenceEquals(selectedQueueItem, item))
            {
                item.Probed = true;
                try
                {
                    await game.UpdateAsync(BuildGameInfo(item), item.System != "PS1", CurrentLookupPolicy(), true);
                    RefreshApplicationStatus(true);
                }
                catch (Exception) { }
            }
            CrashReporter.Write("Selection archive probe: " + ex.Message);
        }
    }
}
