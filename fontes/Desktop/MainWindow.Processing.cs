using Microsoft.UI.Xaml.Automation;

sealed partial class MainWindow
{
    void SignalStop() => Engine.RequestPause();

    void Report(string line)
    {
        if (stopRequested) SignalStop();
        // Track failed entries on the reporting thread itself: the UI drain is
        // asynchronous and must not decide whether a failure is recorded.
        var entryMatch = Regex.Match(line, @"^Entrada (\d+) / \d+:");
        if (entryMatch.Success
            && int.TryParse(entryMatch.Groups[1].Value, CultureInfo.InvariantCulture, out int reported))
        {
            lock (retryTrackLock) reportedRunIndex = reported - 1;
        }
        else if (line.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            lock (retryTrackLock)
            {
                if (reportedRunIndex >= 0 && reportedRunIndex < activeRunPaths.Count)
                    failedQueuePaths.Add(activeRunPaths[reportedRunIndex]);
            }
        }
        pendingReports.Enqueue(line);
        ScheduleReportDrain();
    }

    void SetActiveRunPaths(List<string> paths)
    {
        lock (retryTrackLock)
        {
            activeRunPaths = paths ?? new List<string>();
            reportedRunIndex = -1;
            activeRunSizes.Clear();
            foreach (string path in activeRunPaths)
            {
                var item = queueItems.FirstOrDefault(q =>
                    string.Equals(q.Path, path, StringComparison.OrdinalIgnoreCase));
                activeRunSizes.Add(item?.Size ?? 0);
            }
        }
    }

    string ActiveRunPathAt(int runIndex)
    {
        lock (retryTrackLock)
        {
            return runIndex >= 0 && runIndex < activeRunPaths.Count
                ? activeRunPaths[runIndex] : null;
        }
    }

    int ResolveDisplayIndex(int runIndex)
    {
        string path = ActiveRunPathAt(runIndex);
        if (path == null) return runIndex;
        int found = queueItems.FindIndex(q =>
            string.Equals(q.Path, path, StringComparison.OrdinalIgnoreCase));
        return found >= 0 ? found : runIndex;
    }

    void ScheduleReportDrain()
    {
        if (closed) return;
        if (Interlocked.CompareExchange(ref reportScheduled, 1, 0) == 0)
            DispatcherQueue.TryEnqueue(DrainReports);
    }

    // One dispatcher callback handles a bounded batch of engine reports; consecutive
    // progress/percentage and game-fact lines are coalesced so bursts cannot flood UI.
    void DrainReports()
    {
        try
        {
            int processed = 0;
            string pendingProgress = null, pendingGame = null;
            void FlushPending()
            {
                if (pendingProgress != null) { ApplyReport(pendingProgress); pendingProgress = null; }
                if (pendingGame != null) { ApplyReport(pendingGame); pendingGame = null; }
            }
            while (processed < 250 && pendingReports.TryDequeue(out string line))
            {
                processed++;
                if (line.StartsWith("Etapa:", StringComparison.Ordinal))
                {
                    pendingProgress = line;
                    continue;
                }
                if (line.StartsWith("GUI_GAME:", StringComparison.Ordinal))
                {
                    pendingGame = line;
                    continue;
                }
                FlushPending();
                ApplyReport(line);
            }
            FlushPending();
        }
        finally
        {
            Interlocked.Exchange(ref reportScheduled, 0);
            if (!closed && !pendingReports.IsEmpty) ScheduleReportDrain();
        }
    }

    void ApplyReport(string line)
    {
        if (closed) return;
        if (HandleStructuredProgress(line)) return;
        if (line.StartsWith("GUI_GAME:"))
        {
            try
            {
                var info = JsonData.Read<GameInfo>(Encoding.UTF8.GetString(Convert.FromBase64String(line[9..])));
                int index = currentEntryIndex;
                QueueItem affected = index >= 0 && index < queueItems.Count ? queueItems[index] : null;
                if (affected != null && info.CurrentFormat.StartsWith("CHD", StringComparison.OrdinalIgnoreCase)
                    && info.CurrentSize > 0)
                {
                    affected.ChdSize = info.CurrentSize;
                    affected.ChdFormat = info.CurrentFormat;
                }
                bool selectedIsAffected = affected != null && ReferenceEquals(affected, selectedQueueItem);
                if (selectedIsAffected || index < 0)
                {
                    bool ps2 = info.System == "PS2" || info.System != "PS1"
                        && selectedQueueItem?.System != "PS1";
                    _ = game.UpdateAsync(info, ps2, CurrentLookupPolicy());
                }
            }
            catch (Exception ex) { AddActivity("ERROR: Game data: " + ex.Message, LogSeverity.Error); }
            return;
        }
        if (line.StartsWith("GUI_")) return;

        if (Regex.IsMatch(line, @"^Entrada \d+ / \d+:"))
        {
            var match = Regex.Match(line, @"^Entrada (\d+) / (\d+):\s*(.*)$");
            if (match.Success)
            {
                int index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
                int total = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                runEntryIndex = index;
                currentEntryIndex = ResolveDisplayIndex(index);
                currentFile = match.Groups[3].Value;
                currentEntrySize = currentEntryIndex >= 0 && currentEntryIndex < queueItems.Count
                    ? queueItems[currentEntryIndex].Size : 0;
                bool extractionPlanned = MediaFiles.IsArchive(currentFile)
                    || MediaFiles.Extension(currentFile).Equals(".chd", StringComparison.OrdinalIgnoreCase);
                progress.StartEntry(index, total, extractionPlanned, currentFile);
                lastBatchDone = 0;
                lastBatchTotal = total;
                if (!clock.IsRunning) clock.Restart();
                activity = Localization.T("Analyzing");
                ApplyProgressToUi();
            }
        }

        if (line.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            string failedPath = ActiveRunPathAt(runEntryIndex);
            if (!string.IsNullOrEmpty(failedPath))
            {
                lock (retryTrackLock) failedQueuePaths.Add(failedPath);
                UpdateRetryButton();
            }
        }

        var batchMatch = Regex.Match(line, @"^Lote .*?: ([\d.,]+)% \((\d+)/(\d+)\)");
        if (batchMatch.Success)
        {
            lastBatchDone = int.Parse(batchMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            lastBatchTotal = int.Parse(batchMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            int success = ParseBatchCount(line, "Successes", "Sucessos");
            int existing = ParseBatchCount(line, "Existing", "Existentes");
            int errors = ParseBatchCount(line, "Errors", "Erros");
            progress.LegacyBatch(lastBatchDone, lastBatchTotal,
                success >= 0 ? success : -1, existing >= 0 ? existing : -1, errors >= 0 ? errors : -1);
            double percent = ParseNumber(batchMatch.Groups[1].Value);
            if (percent >= 100) { clock.Stop(); }
            ApplyProgressToUi();
        }

        var progressLine = Regex.Match(line, @"^Etapa:\s*(\d+(?:[.,]\d+)?)%");
        if (progressLine.Success)
        {
            if (progress.EntryActive && !structuredEngineProgress)
            {
                progress.SetStageFraction(ParseNumber(progressLine.Groups[1].Value) / 100.0);
                ApplyProgressToUi();
            }
            return;
        }

        if (line.StartsWith("Comprimindo") || line.StartsWith("Compressing"))
        {
            activity = Localization.T("Encoding");
            progress.BeginStage(ProgressTracker.Converting, false, 0);
            ApplyProgressToUi();
        }
        else if (line.StartsWith("Converting to CHD v4") || line.StartsWith("Convertendo"))
        {
            activity = Localization.T("Converting to CHD v4");
            progress.BeginStage(ProgressTracker.Converting, true);
            ApplyProgressToUi();
        }
        else if (line.StartsWith("Descompactando") || line.StartsWith("Extraindo") || line.StartsWith("Extracting"))
        {
            activity = Localization.T("Extracting");
            progress.BeginStage(ProgressTracker.Extracting, false, 0);
            ApplyProgressToUi();
        }
        else if (line.StartsWith("Verificando") || line.StartsWith("Verifying"))
        {
            activity = Localization.T("Verifying");
            progress.BeginStage(ProgressTracker.Verifying, false, 0);
            ApplyProgressToUi();
        }
        else if (line.StartsWith("Analyzing") || line.StartsWith("Analisando"))
        {
            activity = Localization.T("Analyzing");
            progress.BeginStage(ProgressTracker.Preparing, true);
            ApplyProgressToUi();
        }
        else if (line.StartsWith("Saved:") || line.StartsWith("Salvo:"))
        {
            activity = Localization.T("Finalizing");
            ApplyProgressToUi();
        }
        if (!line.StartsWith("Etapa:"))
        {
            if (!progress.EntryActive && (running || engineActive))
            {
                status.Text = activity.Length > 0 ? activity : status.Text;
                currentStep.Text = currentFile.Length > 0
                    ? Localization.T("Current file") + ": " + currentFile
                    : Localization.T("Ready");
            }
        }
        AddActivity(TranslateReport(line), null);
        UpdateHeaderStatus();
    }

    static int ParseBatchCount(string line, string name, string localizedName)
    {
        var match = Regex.Match(line, name + @":\s*(\d+)", RegexOptions.IgnoreCase);
        if (!match.Success) match = Regex.Match(line, localizedName + @":\s*(\d+)", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out int value)
            ? value : -1;
    }

    static double ParseNumber(string value) =>
        double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? parsed : 0;

    string BuildContext()
    {
        var parts = new List<string>();
        if (activeProfileLabel.Length > 0) parts.Add(activeProfileLabel);
        if (activeVariantLabel.Length > 0) parts.Add(activeVariantLabel);
        if (currentFile.Length > 0)
        {
            string index = currentEntryIndex >= 0 && queueItems.Count > 0
                ? $"{currentEntryIndex + 1}/{queueItems.Count} " : "";
            parts.Add(index + currentFile);
        }
        return string.Join(" · ", parts);
    }

    void AddActivity(string text, LogSeverity? severity)
    {
        activityLog?.Add(text, severity, BuildContext());
        logPanel?.Invalidate();
    }

    HashSet<string> SnapshotFailedPaths()
    {
        lock (retryTrackLock)
            return new HashSet<string>(failedQueuePaths, StringComparer.OrdinalIgnoreCase);
    }

    void UpdateRetryButton()
    {
        if (running || analysisPending)
        {
            // Collapsed during a run or a pending queue analysis; refreshed when it settles.
            retryFailed.Visibility = Visibility.Collapsed;
            return;
        }
        var snapshot = SnapshotFailedPaths();
        int count = 0;
        if (snapshot.Count > 0)
        {
            var queuePaths = new HashSet<string>(
                queueItems.Select(q => q.Path).Where(p => !string.IsNullOrWhiteSpace(p)),
                StringComparer.OrdinalIgnoreCase);
            foreach (string path in snapshot)
                if (queuePaths.Contains(path)) count++;
        }
        retryFailed.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (count > 0)
        {
            Describe(retryFailed, AppGlyph.Refresh, "Retry failed", OptionHelp.RetryFailed);
            AutomationProperties.SetName(retryFailed,
                Localization.T("Retry failed") + " (" + count + ")");
        }
    }

    internal static List<string> RetryPathsFor(IReadOnlyList<QueueItem> items, ISet<string> failedPaths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Path)) continue;
            if (!failedPaths.Contains(item.Path)) continue;
            if (seen.Add(item.Path)) result.Add(item.Path);
        }
        return result;
    }

    async Task StartRetryFailedAsync()
    {
        if (running || analysisPending) return;
        var failedSnapshot = SnapshotFailedPaths();
        if (failedSnapshot.Count == 0) return;
        var failedPaths = RetryPathsFor(queueItems, failedSnapshot);
        if (failedPaths.Count == 0) return;
        savedExplicitQueueFiles = new List<string>(explicitQueueFiles);
        savedExplicitDisplayFiles = new List<string>(explicitDisplayFiles);
        explicitQueueFiles.Clear();
        explicitQueueFiles.AddRange(failedPaths);
        // Keep failedQueuePaths until StartAsync has validated the run; it clears them
        // once running, and the finally below restores the prior explicit queue.
        retryRunActive = true;
        await StartAsync();
    }

    static string LocalizeConfigurationLine(string line)
    {
        if (!Localization.IsPortuguese) return line;
        string prefix = "";
        string body = line;
        if (line.StartsWith("Entry configuration: ", StringComparison.Ordinal))
        {
            prefix = Localization.T("Entry configuration: ");
            body = line["Entry configuration: ".Length..];
        }
        else if (line.StartsWith("Configuration: ", StringComparison.Ordinal))
        {
            prefix = Localization.T("Configuration: ");
            body = line["Configuration: ".Length..];
        }
        else return line;
        var parts = body.Split(" | ", StringSplitOptions.None);
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.StartsWith("Profile: ", StringComparison.Ordinal)) part = "Perfil: " + part[9..];
            else if (part.StartsWith("Media: ", StringComparison.Ordinal)) part = "Mídia: " + part[7..];
            else if (part.StartsWith("Command: ", StringComparison.Ordinal)) part = "Comando: " + part[9..];
            else if (part.StartsWith("CHD version: ", StringComparison.Ordinal)) part = "Versão do CHD: " + part[13..];
            else if (part.StartsWith("Threads: ", StringComparison.Ordinal)) part = "Threads: " + part[9..];
            else if (part.StartsWith("Hunk: ", StringComparison.Ordinal)) part = "Hunk: " + part[6..];
            part = part.Replace("Extraction memory: limit ", "Memória de extração: limite ")
                .Replace("Verification: enabled (mandatory)", "Verificação: ativada (obrigatória)")
                .Replace("Pipeline: " + ConfigurationLog.PipelineStrategy,
                    "Pipeline: sequencial com pré-extração controlada (profundidade 1)")
                .Replace("Save covers: on", "Salvar capas: ligado")
                .Replace("Save covers: off", "Salvar capas: desligado")
                .Replace("Delete originals: on", "Excluir originais: ligado")
                .Replace("Delete originals: off", "Excluir originais: desligado")
                .Replace("(auto)", "(automático)")
                .Replace("(fixed wrapper)", "(wrapper fixo)")
                .Replace("DEFLATE (chd-v4 wrapper)", "DEFLATE (wrapper chd-v4)")
                .Replace("Unavailable", Localization.T("Unavailable"));
            parts[i] = part;
        }
        return prefix + string.Join(" | ", parts);
    }

    internal static string TranslateReport(string line)
    {
        line = LocalizeConfigurationLine(line);
        // Composite lines carry several labels; normalize every label, not only the prefix.
        if (Localization.IsPortuguese)
        {
            line = line.Replace("verification: enabled", "verificação: ativada")
                .Replace("Successes:", "Sucessos:")
                .Replace("Existing:", "Existentes:")
                .Replace("Errors:", "Erros:")
                .Replace("(auto)", "(automático)");
        }
        else
        {
            line = line.Replace("Sucessos:", "Successes:")
                .Replace("Existentes:", "Existing:")
                .Replace("Erros:", "Errors:")
                .Replace("(automático)", "(auto)")
                .Replace("verificação: ativada", "verification: enabled");
        }
        foreach (var (source, key) in new (string, string)[]
        {
            ("Entrada ", "Input "), ("Input ", "Input "),
            ("Lote ", "Batch "), ("Batch ", "Batch "),
            ("Comprimindo", "Encoding"), ("Compressing", "Encoding"),
            ("Convertendo para CHD v4", "Converting to CHD v4"),
            ("Converting to CHD v4", "Converting to CHD v4"),
            ("Descompactando", "Extracting"), ("Extraindo", "Extracting"), ("Extracting", "Extracting"),
            ("Verificando", "Verifying"), ("Verifying", "Verifying"),
            ("Analisando: ", "Analyzing: "), ("Analyzing: ", "Analyzing: "),
            ("Analisando", "Analyzing"), ("Analyzing", "Analyzing"),
            ("Tipo:", "Type:"), ("ERRO:", "ERROR:"), ("ERROR:", "ERROR:"),
            ("Já existente:", "Already exists:"), ("Already exists:", "Already exists:"),
            ("Salvo:", "Saved:"), ("Saved:", "Saved:"),
            ("Cover saved: ", "Cover saved: "),
            ("Warning: cover unavailable; cover file was not saved: ",
                "Warning: cover unavailable; cover file was not saved: "),
            ("Warning: cover image is invalid; cover file was not saved: ",
                "Warning: cover image is invalid; cover file was not saved: "),
            ("Warning: cover target path is invalid; cover file was not saved.",
                "Warning: cover target path is invalid; cover file was not saved."),
            ("Warning: cover not saved because the destination already exists: ",
                "Warning: cover not saved because the destination already exists: "),
            ("Warning: cover save failed for ", "Warning: cover save failed for "),
            ("Warning: cover save failed: ", "Warning: cover save failed: "),
            ("Perfil:", "Profile:"), ("Profile:", "Profile:"),
            ("Fonte:", "Source:"), ("Source:", "Source:"),
            ("Codificador:", "Encoder:"), ("Encoder:", "Encoder:"),
            ("Concluído:", "Done:"), ("Done:", "Done:"),
            ("Aviso:", "Warning:"), ("Warning:", "Warning:"),
            ("Resultado:", "Result:"), ("Result:", "Result:"),
            ("Ferramenta stdout:", "Tool stdout:"), ("Tool stdout:", "Tool stdout:"),
            ("Ferramenta stderr:", "Tool stderr:"), ("Tool stderr:", "Tool stderr:"),
            ("Memória de extração: limite ", "Extraction memory: limit "),
            ("Extraction memory: limit ", "Extraction memory: limit "),
            ("Pipeline: sequencial com pré-extração controlada (profundidade 1)",
                "Pipeline: sequential with controlled pre-extraction (depth 1)"),
            ("Pipeline: sequential with controlled pre-extraction (depth 1)",
                "Pipeline: sequential with controlled pre-extraction (depth 1)"),
            ("Conversion cancelled; original files preserved.",
                "Conversion cancelled; original files preserved."),
            ("Cancelando: encerrando processos...", "Canceling: stopping helper processes..."),
            ("Cancelando: limpando arquivos temporários...", "Canceling: cleaning temporary files..."),
            ("Cancelando: limpando temporários da entrada...", "Canceling: cleaning entry temporary files..."),
            ("Cancelando: limpeza da entrada concluída.", "Canceling: entry cleanup complete."),
            ("Cancelando: interrompendo pré-extração...", "Canceling: stopping pre-extraction..."),
            ("Cancelando: pré-extração encerrada e limpa.", "Canceling: pre-extraction stopped and cleaned."),
            ("Cancelando: extração interrompida.", "Canceling: extraction stopped."),
            ("Early identification: ", "Early identification: "),
            ("Cancelando", "Canceling"), ("Canceling", "Canceling")
        })
        {
            if (line.StartsWith(source, StringComparison.OrdinalIgnoreCase))
                return Localization.T(key) + line[source.Length..];
        }
        return line;
    }

    async Task StartAsync()
    {
        if (running || analysisPending) return;
        analysisDebounce?.Stop();
        analysisGeneration++;
        try
        {
            if (queueItems.Count == 0)
                throw new InvalidOperationException(Localization.T("Select files or scan a folder before starting."));
            var options = BuildSettingsFromUi();
            if (selectedProfile == EncoderProfileKind.Manual)
            {
                string manualError = EncoderProfiles.ValidateManual(options);
                if (manualError.Length > 0) throw new InvalidOperationException(manualError);
            }
            else if (selectedProfile == EncoderProfileKind.Custom)
            {
                string customError = ValidateCurrentCustom(includeName: true);
                if (customError.Length > 0) throw new InvalidOperationException(Localization.T(customError));
                if (customDirty)
                    AddActivity(Localization.T("Unsaved custom profile changes are used for this run only; use Save profile to persist."),
                        LogSeverity.Warning);
            }
            options.Validate();
            if (compatibilityBlocked)
                throw new InvalidOperationException(Localization.T("Resolve the profile or queue incompatibility first."));
            profileUserChosen = true;
            SavePreferences();

            while (pendingReports.TryDequeue(out _)) { }
            running = true;
            engineActive = true;
            lock (retryTrackLock) failedQueuePaths.Clear();
            runEntryIndex = -1;
            SetActiveRunPaths(explicitQueueFiles.Count > 0
                ? new List<string>(explicitQueueFiles)
                : queueItems.Select(q => q.Path).ToList());
            UpdateRetryButton();
            stopRequested = false;
            cancelRequested = false;
            currentEntryIndex = -1;
            currentFile = "";
            currentEntrySize = 0;
            lastBatchDone = 0;
            lastBatchTotal = 0;
            queuedTotalSize = queueItems.Sum(i => i.Size);
            BeginProgressTracking(activeRunPaths.Count);
            SetSettingsEnabled(false);
            stop.IsEnabled = true;
            stopNow.IsEnabled = true;
            start.IsEnabled = false;
            etaText.Text = "—";
            status.Text = Localization.T("Starting…");
            currentStep.Text = Localization.T("Preparing queue");
            elapsed.Text = "00:00:00";
            speedText.Text = "— MiB/s";
            telemetry.ResetHistory();
            activity = Localization.T("Starting…");
            clock.Restart();

            activeProfileLabel = options.ProfileName.Length > 0 ? options.ProfileName
                : Localization.T(EncoderProfiles.Find(selectedProfile).NameKey);
            var selection = BundledTools.Selection;
            activeVariantLabel = selection == null ? Localization.T("Unavailable") : selection.DisplayName;
            if (options.LegacyCompatibility) activeVariantLabel += " + chd-v4";
            // Profile/binary stay in the log context (BuildContext); do not duplicate them here.
            AddActivity(Localization.T("Starting conversion"), LogSeverity.Step);
            logPanel?.Refresh(true);
            UpdateHeaderStatus();

            Engine.PrepareRun();
            int result = await Task.Run(() => Engine.Run(options, Report));
            engineActive = false;
            stop.IsEnabled = false;
            stopNow.IsEnabled = false;
            // Flush all reports produced before Engine.Run returned, then show the
            // final result so tail lines cannot overwrite completed UI state.
            for (int i = 0; i < 50 && !pendingReports.IsEmpty; i++) DrainReports();
            status.Text = result switch
            {
                0 => Localization.T("Conversion complete"),
                2 => cancelRequested ? Localization.T("Stopped now; temporary files removed")
                    : Localization.T("Stopped after the current input"),
                _ => Localization.T("Completed with errors; see the log")
            };
            LogSeverity finalSeverity = result == 0 ? LogSeverity.Success
                : result == 2 ? (cancelRequested ? LogSeverity.Warning : LogSeverity.Info)
                : LogSeverity.Error;
            string resultText = Localization.T("Result") + ": " + status.Text;
            if (result == 2 && !cancelRequested && lastBatchTotal > lastBatchDone)
            {
                int remaining = lastBatchTotal - lastBatchDone;
                resultText += " — " + remaining + " "
                    + Localization.T("entries remain; press Start to resume");
            }
            AddActivity(resultText, finalSeverity);
            UpdateRetryButton();
            etaText.Text = "—";
            clock.Stop();
            ApplyProgressToUi(false);
            if (result == 0 && selectedQueueItem != null && selectedQueueItem.ChdSize == 0)
            {
                // Engine GUI_GAME messages carry the verified final CHD facts.
                UpdateSelectedGame();
            }
        }
        catch (Exception ex)
        {
            status.Text = Localization.T("Error") + ": " + ex.Message;
            AddActivity("ERROR: " + ex.Message, LogSeverity.Error);
            logPanel?.Refresh(true);
        }
        finally
        {
            // Yield to the dispatcher (bounded) so queued reports drain before retry
            // state is evaluated below; failure lines are already tracked on the
            // reporting thread, this only flushes UI application of the tail.
            for (int drainAttempt = 0; drainAttempt < 20 && !pendingReports.IsEmpty; drainAttempt++)
            {
                ScheduleReportDrain();
                await Task.Delay(25).ConfigureAwait(true);
            }
            clock.Stop();
            engineActive = false;
            Engine.FinishPreparedRun();
            running = false;
            if (retryRunActive)
            {
                // A retry run narrowed the queue to the failed subset; restore the
                // user's prior explicit selection so the next Start runs exactly the
                // queue shown in the UI (never an implicit whole-folder scan).
                retryRunActive = false;
                explicitQueueFiles.Clear();
                if (savedExplicitQueueFiles != null) explicitQueueFiles.AddRange(savedExplicitQueueFiles);
                explicitDisplayFiles.Clear();
                if (savedExplicitDisplayFiles != null) explicitDisplayFiles.AddRange(savedExplicitDisplayFiles);
                savedExplicitQueueFiles = null;
                savedExplicitDisplayFiles = null;
            }
            UpdateRetryButton();
            stopRequested = false;
            cancelRequested = false;
            currentFile = "";
            currentSpeedMiBps = null;
            currentEtaSeconds = null;
            speedText.Text = "— MiB/s";
            etaText.Text = "—";
            ApplyProgressToUi(false);
            SetSettingsEnabled(true);
            stop.IsEnabled = false;
            stopNow.IsEnabled = false;
            UpdateStartEnabled();
            UpdateSpace();
            UpdateHeaderStatus();
            logPanel?.Refresh(true);
            if (closeInProgress && !closed)
                ScheduleCloseOnce();
        }
    }

    void RequestStop()
    {
        if (!running || !engineActive) return;
        stopRequested = true;
        progress.MarkPauseRequested();
        SignalStop();
        stop.IsEnabled = false;
        status.Text = Localization.T("Pause requested; finishing the current input…");
        AddActivity(status.Text, LogSeverity.Warning);
        logPanel?.Invalidate();
        RefreshProgressSpeedEta();
        UpdateHeaderStatus();
    }

    void ScheduleCloseOnce()
    {
        if (closeScheduled || closed) return;
        closeScheduled = true;
        closeCompleted = true;
        DispatcherQueue.TryEnqueue(Close);
    }

    bool HandleClosingRequest()
    {
        if (closeCompleted || !running) return false;
        if (!closeInProgress)
        {
            closeInProgress = true;
            if (engineActive)
            {
                AddActivity(Localization.T("Closing: canceling active conversion and cleaning temporary files…"),
                    LogSeverity.Warning);
                RequestStopNow();
                logPanel?.Invalidate();
            }
            _ = CompleteCloseWhenIdleAsync();
        }
        return true;
    }

    void RequestStopNow()
    {
        if (!running || !engineActive) return;
        bool first = !cancelRequested;
        cancelRequested = true;
        progress.MarkCancelRequested();
        RefreshProgressSpeedEta();
        if (first)
        {
            // UI feedback is immediate and non-blocking; Engine.CancelNow only
            // signals lightweight callbacks, while process termination and
            // cleanup run asynchronously on worker threads.
            status.Text = Localization.T("Canceling and removing temporary files…");
            currentStep.Text = Localization.T("Canceling: stopping current conversion…");
            activity = Localization.T("Canceling");
            AddActivity(Localization.T("Canceling: stopping current conversion…"), LogSeverity.Warning);
            AddActivity(Localization.T("Canceling: stopping helper processes..."), LogSeverity.Warning);
            AddActivity(Localization.T("Canceling: cleaning temporary files..."), LogSeverity.Warning);
        }
        stopNow.IsEnabled = stop.IsEnabled = false;
        Engine.CancelNow();
        logPanel?.Invalidate();
        UpdateHeaderStatus();
    }

    async Task CompleteCloseWhenIdleAsync()
    {
        bool warned = false;
        for (int attempt = 0; !closed; attempt++)
        {
            if (!running)
            {
                ScheduleCloseOnce();
                return;
            }
            if (attempt == 600 && !warned)
            {
                warned = true;
                AddActivity(Localization.T("Closing: cleanup is taking longer than expected…"),
                    LogSeverity.Warning);
                logPanel?.Invalidate();
            }
            await Task.Delay(50).ConfigureAwait(true);
        }
    }

    void UpdateHeaderStatus()
    {
        if (statusHeader == null) return;
        string state = status.Text;
        if (state.Length > 48) state = state[..48] + "…";
        statusHeader.Text = Localization.T("Status: ") + state;
        int count = queueItems.Count;
        queueHeader.Text = Localization.T("Queue: ") + count + " "
            + (count == 1 ? Localization.T("file") : Localization.T("files"));
        headerElapsed.Text = Localization.T("Elapsed: ") + (elapsed?.Text ?? "00:00:00");
    }

    void UpdateSelectedProgressState()
    {
        if (!running)
        {
            RefreshApplicationStatus(true);
            if (progress.TotalEntries == 0)
            {
                stage.Value = 0;
                batch.Value = 0;
                stagePercent.Text = "0%";
                batchStatus.Text = "0%";
                progressCounts.Text = "";
                etaText.Text = "—";
                speedText.Text = "— MiB/s";
            }
            else
            {
                ApplyProgressToUi(false);
            }
        }
        UpdateHeaderStatus();
    }
}
