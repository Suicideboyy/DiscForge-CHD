sealed partial class MainWindow
{
    async Task RefreshTelemetry()
    {
        if (closed) return;
        elapsed.Text = $"{(int)clock.Elapsed.TotalHours:00}:{clock.Elapsed.Minutes:00}:{clock.Elapsed.Seconds:00}";
        headerElapsed.Text = Localization.T("Elapsed: ") + elapsed.Text;
        RefreshProgressSpeedEta();
        double? speedMiB = currentSpeedMiBps;
        double? eta = currentEtaSeconds;

        if (sampling) return;
        sampling = true;
        try
        {
            var sample = await Task.Run(performance.Read);
            if (closed) return;
            cpu.Text = sample.CpuPercent.HasValue ? $"{sample.CpuPercent:N1}%" : "N/A";
            disk.Text = $"{Localization.T("Read: ")}{Rate(sample.ReadBytesPerSecond)}\n"
                + $"{Localization.T("Write: ")}{Rate(sample.WriteBytesPerSecond)}";
            bool telemetryRunning = running && !progress.PauseRequested && !progress.CancelRequested
                && progress.Stage != ProgressTracker.Cleanup && progress.EntryActive;
            if (!progress.CanEstimate) { speedMiB = null; eta = null; }
            telemetry.PostSnapshotAsync(TelemetrySnapshot.From(sample, stage.Value, batch.Value,
                speedMiB, eta, telemetryRunning));
        }
        catch (Exception ex)
        {
            if (!closed)
            {
                disk.Text = Localization.T("Metrics unavailable") + ": " + ex.Message;
                telemetry.ReportFailure(ex.Message);
            }
        }
        finally { sampling = false; }
    }

    static string FormatEta(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) return "—";
        if (seconds < 1) return "< 1 s";
        int total = (int)Math.Round(seconds);
        if (total < 60) return total + " s";
        if (total < 3600) return $"{total / 60:00}:{total % 60:00}";
        return $"{total / 3600:00}:{total % 3600 / 60:00}:{total % 60:00}";
    }

    static string Rate(double? bytes) => bytes.HasValue
        ? $"{bytes.Value / 1048576:N1} MiB/s" : "N/A";
}
