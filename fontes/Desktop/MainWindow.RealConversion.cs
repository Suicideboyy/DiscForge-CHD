using Microsoft.UI.Windowing;
using System.Text.Json;

/// <summary>
/// Non-intrusive real-conversion UI evidence mode: drives an actual conversion
/// through the real window/engine on an isolated desktop, samples real telemetry
/// history and captures native screenshots while running and after completion.
/// </summary>
sealed partial class MainWindow
{
    async Task RunConversionUiTestAsync(string inputPath, string outputPath, string profileId,
        string reportPath, string shotPrefix)
    {
        var report = new Dictionary<string, object>
        {
            ["phase"] = "P1.0.1",
            ["passed"] = false,
            ["screenshots"] = new List<string>(),
            ["samples"] = new List<Dictionary<string, object>>(),
            ["outputs"] = new List<Dictionary<string, object>>()
        };
        try
        {
            await Task.Delay(900);
            var presenter = AppWindow.Presenter as OverlappedPresenter;
            bool maximized = presenter != null && presenter.State == OverlappedPresenterState.Maximized;
            var kind = EncoderProfiles.Parse(profileId)
                ?? throw new InvalidOperationException("Unknown profile: " + profileId);
            Directory.CreateDirectory(Path.GetFullPath(outputPath));
            suppressInputEvents = true;
            try
            {
                SetInputTextProgrammatic(inputPath);
                output.Text = outputPath;
            }
            finally { suppressInputEvents = false; }
            UpdateSpace();
            await AnalyzeQueueAsync();
            if (queueItems.Count == 0 || queueItems.All(i => !i.Valid))
                throw new InvalidOperationException("Real conversion queue has no valid items.");
            SelectProfile(kind, true);
            UpdateCompatibility();
            UpdateStartEnabled();
            if (compatibilityBlocked)
                throw new InvalidOperationException("Real conversion profile/queue incompatible.");
            MediaKind detectedMedia = queueItems[0].Media == "DVD" ? MediaKind.DVD
                : queueItems[0].Media == "CD" ? MediaKind.CD : MediaKind.Unknown;
            var effective = EncoderProfiles.Resolve(BuildSettingsFromUi(), detectedMedia);
            report["detectedMedia"] = queueItems[0].Media;
            report["effective"] = new Dictionary<string, object>
            {
                ["profileId"] = effective.ProfileId,
                ["media"] = effective.Media.ToString(),
                ["command"] = effective.Command,
                ["chdVersion"] = effective.ChdVersion,
                ["codecs"] = effective.Codecs,
                ["hunk"] = effective.Hunk,
                ["usesWrapper"] = effective.UsesWrapper
            };
            telemetry.ResetHistory();
            var shots = (List<string>)report["screenshots"];
            var captureDetails = new Dictionary<string, object>();
            var run = StartAsync();
            var watch = Stopwatch.StartNew();
            bool capturedDuring = false, capturedLate = false;
            long duringMs = 0;
            double duringStage = 0, duringBatch = 0;
            async Task CaptureActiveAsync(string key, string path)
            {
                await SaveSnapshotAsync(path);
                shots.Add(path);
                captureDetails[key] = new Dictionary<string, object>
                {
                    ["path"] = path,
                    ["atMs"] = watch.ElapsedMilliseconds,
                    ["stagePercent"] = stage.Value,
                    ["batchPercent"] = batch.Value,
                    ["speedText"] = speedText.Text,
                    ["elapsed"] = elapsed.Text,
                    ["status"] = status.Text
                };
            }
            while (!run.IsCompleted && watch.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(80);
                await RefreshTelemetry();
                bool active = running && (stage.Value > 0.5 || !speedText.Text.StartsWith("—"));
                if (active && !capturedDuring)
                {
                    await CaptureActiveAsync("converting", shotPrefix + ".converting.png");
                    capturedDuring = true;
                    duringMs = watch.ElapsedMilliseconds;
                    duringStage = stage.Value;
                    duringBatch = batch.Value;
                }
                if (active && capturedDuring && !capturedLate
                    && watch.ElapsedMilliseconds - duringMs >= 120
                    && (stage.Value > duringStage + 0.1 || batch.Value > duringBatch + 0.1
                        || watch.ElapsedMilliseconds - duringMs >= 350))
                {
                    await CaptureActiveAsync("convertingLate", shotPrefix + ".converting-late.png");
                    capturedLate = true;
                }
            }
            report["captureDetails"] = captureDetails;
            if (!run.IsCompleted)
            {
                RequestStopNow();
                await Task.WhenAny(run, Task.Delay(10000));
                throw new TimeoutException("Real conversion exceeded the 5 minute internal timeout.");
            }
            await run;
            await RefreshTelemetry();
            await Task.Delay(150);
            string completedShot = shotPrefix + ".completed.png";
            await SaveSnapshotAsync(completedShot);
            shots.Add(completedShot);

            var outputs = (List<Dictionary<string, object>>)report["outputs"];
            foreach (string file in Directory.GetFiles(Path.GetFullPath(outputPath), "*.chd"))
            {
                byte[] header = new byte[16];
                using (var stream = File.OpenRead(file))
                    stream.ReadExactly(header);
                int version = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12, 4)) is var v
                    ? (int)v : 0;
                outputs.Add(new Dictionary<string, object>
                {
                    ["path"] = file, ["bytes"] = new FileInfo(file).Length, ["version"] = version
                });
            }
            var history = telemetry.HistorySnapshot();
            var samples = (List<Dictionary<string, object>>)report["samples"];
            foreach (var point in history)
            {
                samples.Add(new Dictionary<string, object>
                {
                    ["timestamp"] = point.Timestamp, ["cpuPercent"] = point.CpuPercent,
                    ["readMiBps"] = point.ReadMiBps, ["writeMiBps"] = point.WriteMiBps,
                    ["speedMiBps"] = point.SpeedMiBps, ["remainingSeconds"] = point.RemainingSeconds,
                    ["stagePercent"] = point.StagePercent, ["batchPercent"] = point.BatchPercent,
                    ["running"] = point.Running
                });
            }
            activityLog.Flush(3000);
            var entries = activityLog.Snapshot("All", ActivityLog.RingCapacity);
            string logText = string.Join("\n", entries.Select(e => e.Text));
            bool profileLogged = logText.Contains("Profile:") || logText.Contains("Perfil:");
            bool encodeLogged = entries.Any(e => e.Text.StartsWith("Encoder:") || e.Text.StartsWith("Codificador:")
                || e.Text.StartsWith("Compressing") || e.Text.StartsWith("Encoding") || e.Text.StartsWith("Comprimindo"));
            bool verifyLogged = entries.Any(e => e.Text.StartsWith("Verifying") || e.Text.StartsWith("Verificando"));
            bool doneLogged = entries.Any(e => e.Text.StartsWith("Done:") || e.Text.StartsWith("Concluído:")
                || e.Text.StartsWith("Saved:") || e.Text.StartsWith("Salvo:") || e.Text.Contains("Conversion complete"));
            bool toolLogged = entries.Any(e => e.Text.StartsWith("Tool stdout:") || e.Text.StartsWith("Tool stderr:"));
            double maxCpu = history.Where(p => p.CpuPercent.HasValue).Select(p => p.CpuPercent.Value).DefaultIfEmpty(0).Max();
            double maxDisk = history.Select(p => (p.ReadMiBps ?? 0) + (p.WriteMiBps ?? 0)).DefaultIfEmpty(0).Max();
            double maxSpeed = history.Where(p => p.SpeedMiBps.HasValue).Select(p => p.SpeedMiBps.Value).DefaultIfEmpty(0).Max();
            double maxStage = history.Select(p => p.StagePercent).DefaultIfEmpty(0).Max();
            double maxBatch = history.Select(p => p.BatchPercent).DefaultIfEmpty(0).Max();
            report["maximizedStartup"] = maximized;
            report["profile"] = EncoderProfiles.Id(kind);
            report["status"] = status.Text;
            report["running"] = running;
            report["window"] = AppWindow.Size.Width + "x" + AppWindow.Size.Height;
            report["logFile"] = activityLog.FilePath;
            report["logEntries"] = entries.Count;
            report["suppressedDuplicates"] = activityLog.SuppressedDuplicates;
            report["logChecks"] = new Dictionary<string, object>
            {
                ["profile"] = profileLogged, ["encode"] = encodeLogged,
                ["verify"] = verifyLogged, ["done"] = doneLogged,
                ["toolOutput"] = toolLogged
            };
            report["metrics"] = new Dictionary<string, object>
            {
                ["maxCpuPercent"] = maxCpu, ["maxDiskMiBps"] = maxDisk,
                ["maxSpeedMiBps"] = maxSpeed, ["maxStagePercent"] = maxStage,
                ["maxBatchPercent"] = maxBatch
            };
            report["logTail"] = entries.TakeLast(12).Select(e => ActivityLog.FormatLine(e)).ToList();
            bool realSamples = history.Count >= 2 && maxCpu > 0 && maxDisk > 0 && maxSpeed > 0
                && (maxStage > 0 || maxBatch > 0);
            bool logOk = profileLogged && encodeLogged && verifyLogged && doneLogged && toolLogged;
            bool capturesOk = captureDetails.ContainsKey("converting")
                && captureDetails.ContainsKey("convertingLate");
            report["passed"] = maximized && capturedDuring && capturedLate && capturesOk && outputs.Count > 0
                && outputs.All(o => (int)o["version"] == effective.ChdVersion) && realSamples && logOk
                && telemetry.Status == "OK";
            report["capturedDuring"] = capturedDuring;
            report["capturedLate"] = capturedLate;
        }
        catch (Exception ex)
        {
            report["passed"] = false;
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
