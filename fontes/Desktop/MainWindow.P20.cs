using System.Text.Json;
using Microsoft.UI.Windowing;

/// <summary>P2.0 release evidence: capture clean, read-only 2.8.0 UI screenshots
/// on an isolated desktop for README and GitHub Pages documentation.</summary>
sealed partial class MainWindow
{
    async Task RunP20UiCaptureAsync(string reportPath, string screenshotDir)
    {
        var report = new Dictionary<string, object> { ["passed"] = false };
        try
        {
            await Task.Delay(1200);
            if (runtimePreparationTask != null)
                await Task.WhenAny(runtimePreparationTask, Task.Delay(12000));
            await Task.Delay(350);
            string shots = Path.GetFullPath(screenshotDir);
            Directory.CreateDirectory(shots);
            var presenter = AppWindow.Presenter as OverlappedPresenter;
            bool maximized = presenter != null && presenter.State == OverlappedPresenterState.Maximized;
            var size = AppWindow.Size;
            var captured = new List<string>();
            async Task Capture(string name)
            {
                string path = Path.Combine(shots, name);
                await SaveSnapshotAsync(path);
                captured.Add(path);
            }
            ShowPage(0);
            await Task.Delay(250);
            await Capture("conversion.png");
            ShowPage(1);
            await Task.Delay(250);
            await Capture("settings.png");
            ShowPage(2);
            await Task.Delay(250);
            aboutChanges.IsExpanded = true;
            await Task.Delay(300);
            await Capture("about.png");
            ShowPage(0);
            await Task.Delay(150);
            report["passed"] = maximized && captured.Count == 3
                && captured.All(p => File.Exists(p) && new FileInfo(p).Length > 5000)
                && input.Text == "" && output.Text == ""
                && queueItems.Count == 0 && customProfiles.Count == 0;
            report["version"] = AppInfo.Version;
            report["displayVersion"] = AppInfo.DisplayVersion;
            report["stage"] = AppInfo.Stage;
            report["maximized"] = maximized;
            report["fresh"] = startupFresh;
            report["window"] = size.Width + "x" + size.Height;
            report["profileCount"] = EncoderProfiles.All.Count;
            report["selectedProfile"] = EncoderProfiles.Id(selectedProfile);
            report["inputEmpty"] = input.Text == "";
            report["outputEmpty"] = output.Text == "";
            report["deleteOriginal"] = delete.IsChecked == true;
            report["customProfiles"] = customProfiles.Count;
            report["queue"] = queueItems.Count;
            report["chdmanVariant"] = BundledTools.Selection?.DisplayName ?? "";
            report["chdmanFile"] = BundledTools.Selection?.FileName ?? "";
            report["mameVersion"] = BundledTools.Selection?.Version ?? "";
            report["screenshots"] = captured;
        }
        catch (Exception ex)
        {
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
