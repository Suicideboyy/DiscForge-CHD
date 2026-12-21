sealed partial class MainWindow
{
    double? currentSpeedMiBps;
    double? currentEtaSeconds;
    bool structuredEngineProgress;

    void BeginProgressTracking(int runTotal)
    {
        structuredEngineProgress = false;
        progress.BeginRun(runTotal);
        currentSpeedMiBps = null;
        currentEtaSeconds = null;
        ApplyProgressToUi(false);
    }

    bool HandleStructuredProgress(string line)
    {
        if (!line.StartsWith("GUI_PROGRESS:", StringComparison.Ordinal)) return false;
        try
        {
            byte[] bytes = Convert.FromBase64String(line["GUI_PROGRESS:".Length..]);
            var ev = JsonData.Read<ProgressEvent>(Encoding.UTF8.GetString(bytes));
            if (ev == null) return true;
            structuredEngineProgress = true;
            progress.Apply(ev);
            if (ev.Index >= 0)
            {
                runEntryIndex = ev.Index;
                currentEntryIndex = ResolveDisplayIndex(ev.Index);
                if (!string.IsNullOrEmpty(ev.File)) currentFile = ev.File;
                if (currentEntryIndex >= 0 && currentEntryIndex < queueItems.Count)
                    currentEntrySize = queueItems[currentEntryIndex].Size;
                else if (ev.Index >= 0 && ev.Index < activeRunSizes.Count)
                    currentEntrySize = activeRunSizes[ev.Index];
            }
            lastBatchDone = progress.Finished;
            lastBatchTotal = progress.TotalEntries;
            ApplyProgressToUi();
        }
        catch (Exception) { }
        return true;
    }

    void ApplyProgressToUi(bool updateStatus = true)
    {
        if (stage == null || batch == null) return;
        bool entryShown = progress.EntryActive || progress.EntryFraction > 0;
        stage.Indeterminate = progress.EntryIndeterminate;
        stage.Value = Math.Clamp(progress.EntryPercent, 0, 100);
        stagePercent.Text = !entryShown ? "0%"
            : progress.EntryIndeterminate ? "…" : FormatPercent(progress.EntryPercent);

        bool queueIndeterminate = progress.QueueIndeterminate;
        batch.Indeterminate = queueIndeterminate;
        batch.Value = Math.Clamp(progress.QueuePercent, 0, 100);
        if (progress.TotalEntries <= 0)
        {
            batchStatus.Text = "0%";
            progressCounts.Text = "";
        }
        else
        {
            string percent = queueIndeterminate ? "…" : FormatPercent(progress.QueuePercent);
            batchStatus.Text = percent + " (" + progress.Finished + "/" + progress.TotalEntries + ")";
            string file = progress.CurrentFile.Length > 0 ? progress.CurrentFile : currentFile;
            int position = progress.CurrentIndex >= 0 ? progress.CurrentIndex + 1
                : Math.Min(progress.TotalEntries, progress.Finished + (progress.EntryActive ? 1 : 0));
            string stageName = Localization.T(ProgressTracker.StageDisplayKey(progress.Stage));
            currentStep.Text = stageName + " · " + Localization.T("File") + " "
                + Math.Max(1, position) + " / " + progress.TotalEntries
                + (file.Length > 0 ? " · " + file : "");
            progressCounts.Text = Localization.T("Done") + ": " + progress.Success
                + " · " + Localization.T("Existing") + ": " + progress.Existing
                + " · " + Localization.T("Failed") + ": " + progress.Failed
                + " · " + Localization.T("Remaining") + ": " + progress.Remaining;
            if (updateStatus && (running || engineActive))
            {
                status.Text = stageName + (progress.EntryIndeterminate ? " — …"
                    : entryShown ? " — " + stagePercent.Text : "");
            }
        }
        RefreshProgressSpeedEta();
        UpdateHeaderStatus();
    }

    static string FormatPercent(double percent)
    {
        if (!double.IsFinite(percent)) return "0%";
        double value = Math.Clamp(percent, 0, 100);
        return value >= 99.95 ? "100%"
            : value.ToString("0.0", CultureInfo.CurrentCulture) + "%";
    }

    void ComputeProcessedBytes(out long processed, out long total)
    {
        processed = 0;
        total = 0;
        int totalEntries = Math.Max(0, progress.TotalEntries);
        long runTotal = 0;
        bool sizesKnown = activeRunSizes.Count == totalEntries && totalEntries > 0;
        if (sizesKnown)
        {
            for (int i = 0; i < totalEntries; i++)
            {
                long size = activeRunSizes[i];
                if (size <= 0) sizesKnown = false;
                runTotal += size;
            }
        }
        if (sizesKnown && runTotal > 0)
        {
            total = runTotal;
            int finished = Math.Clamp(progress.Finished, 0, totalEntries);
            for (int i = 0; i < finished; i++) processed += activeRunSizes[i];
            if (progress.EntryActive && progress.CurrentIndex >= 0
                && progress.CurrentIndex < activeRunSizes.Count)
            {
                processed += (long)(activeRunSizes[progress.CurrentIndex] * progress.EntryFraction);
            }
        }
        else if (currentEntrySize > 0 && totalEntries == 1)
        {
            total = currentEntrySize;
            double entries = progress.Finished + (progress.EntryActive ? progress.EntryFraction : 0);
            processed = (long)(currentEntrySize * entries);
        }
        processed = Math.Clamp(processed, 0, Math.Max(0, total));
    }

    void RefreshProgressSpeedEta()
    {
        if (speedText == null || etaText == null) return;
        ComputeProcessedBytes(out long processed, out long total);
        double? speed = ProgressTracker.EffectiveSpeedMiBps(processed, clock.Elapsed, progress);
        double? eta = ProgressTracker.RemainingSeconds(processed, total, speed, progress);
        currentSpeedMiBps = speed;
        currentEtaSeconds = eta;
        speedText.Text = speed.HasValue && speed.Value > 0
            ? speed.Value.ToString("N1", CultureInfo.CurrentCulture) + " MiB/s" : "— MiB/s";
        etaText.Text = eta.HasValue ? FormatEta(eta.Value) : "—";
    }
}
