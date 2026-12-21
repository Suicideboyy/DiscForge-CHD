using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

/// <summary>
/// Native XAML telemetry panel: real CPU, disk read/write, conversion speed and
/// operation progress history. Native rendering makes screenshots reliable and
/// keeps the visible values accessible without a WebView surface.
/// </summary>
sealed class TelemetryPanel : Grid, IDisposable
{
    public const int MaxSamples = 1800;
    public const int DisplayPointLimit = 90;
    public static readonly TimeSpan HistoryWindow = TimeSpan.FromSeconds(90);
    readonly List<TelemetryHistoryPoint> history = new();
    readonly Chart cpuChart, diskChart, speedChart, progressChart;
    bool disposed;

    public string Status { get; private set; } = "Waiting";
    public int HistoryCount => history.Count;
    public string ProgressTitle => progressChart.Title.Text;
    public bool AccessibilityReady =>
        !string.IsNullOrWhiteSpace(AutomationProperties.GetName(cpuChart.Root))
        && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(diskChart.Root))
        && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(speedChart.Root))
        && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(progressChart.Root))
        && !string.IsNullOrWhiteSpace(cpuChart.Value.Text)
        && !string.IsNullOrWhiteSpace(diskChart.Value.Text)
        && !string.IsNullOrWhiteSpace(speedChart.Value.Text)
        && !string.IsNullOrWhiteSpace(progressChart.Value.Text);

    public TelemetryPanel()
    {
        ColumnSpacing = 8;
        RowSpacing = 8;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition());
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition());
        cpuChart = MakeChart("CPU", VisualTheme.Accent, null);
        diskChart = MakeChart("Disk I/O", VisualTheme.Warning, VisualTheme.Teal);
        speedChart = MakeChart("Conversion speed", VisualTheme.Teal, null);
        progressChart = MakeChart("Progress", VisualTheme.Accent, VisualTheme.Teal);
        Add(cpuChart.Root, 0, 0);
        Add(diskChart.Root, 0, 1);
        Add(speedChart.Root, 1, 0);
        Add(progressChart.Root, 1, 1);
        RefreshLanguage();
        DrawAll();
    }

    void Add(FrameworkElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Children.Add(element);
    }

    Chart MakeChart(string titleKey, SolidColorBrush primary, SolidColorBrush secondary)
    {
        var chart = new Chart(titleKey, primary, secondary);
        chart.Canvas.SizeChanged += (_, _) => DrawAll();
        return chart;
    }

    sealed class Chart
    {
        public Border Root;
        public TextBlock Title;
        public TextBlock Value;
        public Canvas Canvas;
        public readonly List<Polyline> PrimaryLines = new();
        public readonly List<Polyline> SecondaryLines = new();
        public Ellipse PrimaryDot;
        public Ellipse SecondaryDot;
        public string TitleKey;
        public SolidColorBrush PrimaryBrush;
        public SolidColorBrush SecondaryBrush;

        public Chart(string titleKey, SolidColorBrush primary, SolidColorBrush secondary)
        {
            TitleKey = titleKey;
            PrimaryBrush = primary;
            SecondaryBrush = secondary;
            Title = VisualTheme.Label("");
            Value = VisualTheme.Text("—", 11.5, true);
            var header = new Grid { ColumnSpacing = 4 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Title);
            Grid.SetColumn(Value, 1);
            header.Children.Add(Value);
            Canvas = new Canvas { Height = 40, HorizontalAlignment = HorizontalAlignment.Stretch };
            var guide = new Line
            {
                Stroke = VisualTheme.Outline, StrokeThickness = 0.7, Opacity = 0.65,
                X1 = 0, Y1 = 20, X2 = 1000, Y2 = 20
            };
            Canvas.Children.Add(guide);
            Canvas.SizeChanged += (_, _) =>
            {
                if (Canvas.ActualWidth > 0)
                {
                    guide.X2 = Canvas.ActualWidth;
                    guide.Y1 = guide.Y2 = Canvas.ActualHeight / 2;
                }
            };
            PrimaryDot = MakeDot(primary);
            Canvas.Children.Add(PrimaryDot);
            if (secondary != null)
            {
                SecondaryDot = MakeDot(secondary);
                Canvas.Children.Add(SecondaryDot);
            }
            var body = new StackPanel { Spacing = 2 };
            body.Children.Add(header);
            body.Children.Add(Canvas);
            Root = new Border
            {
                Background = VisualTheme.Inset, BorderBrush = VisualTheme.Outline,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 5, 7, 5), Child = body
            };
        }

        static Ellipse MakeDot(SolidColorBrush brush) => new()
        {
            Width = 4.5, Height = 4.5, Fill = brush, Visibility = Visibility.Collapsed,
            IsHitTestVisible = false
        };
    }

    public void RefreshLanguage()
    {
        cpuChart.Title.Text = Localization.T("CPU");
        diskChart.Title.Text = Localization.T("Disk I/O");
        speedChart.Title.Text = Localization.T("Conversion speed");
        progressChart.Title.Text = Localization.T("Progress");
        RedrawValues();
    }

    static string Format(double? value, string suffix = "") => value.HasValue
        ? value.Value.ToString("N1", CultureInfo.InvariantCulture) + suffix : "N/A";

    public void ReportFailure(string message)
    {
        if (disposed) return;
        Status = "Unavailable" + (string.IsNullOrWhiteSpace(message) ? "" : ": " + message);
        AutomationProperties.SetName(cpuChart.Root, Localization.T("CPU") + ": " + cpuChart.Value.Text + " · " + Status);
        AutomationProperties.SetName(diskChart.Root, Localization.T("Disk I/O") + ": " + diskChart.Value.Text + " · " + Status);
        AutomationProperties.SetName(speedChart.Root, Localization.T("Conversion speed") + ": " + speedChart.Value.Text + " · " + Status);
        AutomationProperties.SetName(progressChart.Root, Localization.T("Progress") + ": " + progressChart.Value.Text + " · " + Status);
    }

    public void PostSnapshotAsync(TelemetrySnapshot snapshot)
    {
        if (disposed || snapshot == null) return;
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(() => AddSnapshot(snapshot));
            return;
        }
        AddSnapshot(snapshot);
    }

    void AddSnapshot(TelemetrySnapshot snapshot)
    {
        if (disposed) return;
        DateTime now = snapshot.Timestamp.ToUniversalTime();
        DateTime cutoff = now - HistoryWindow;
        history.RemoveAll(p => DateTimeOffset.TryParse(p.Timestamp, CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var stamp) && stamp.UtcDateTime < cutoff);
        history.Add(new TelemetryHistoryPoint
        {
            Timestamp = now.ToString("O", CultureInfo.InvariantCulture),
            CpuPercent = snapshot.CpuPercent,
            ReadMiBps = snapshot.ReadMiBps,
            WriteMiBps = snapshot.WriteMiBps,
            SpeedMiBps = snapshot.SpeedMiBps,
            RemainingSeconds = snapshot.RemainingSeconds,
            StagePercent = snapshot.StagePercent,
            BatchPercent = snapshot.BatchPercent,
            Running = snapshot.Running
        });
        while (history.Count > MaxSamples) history.RemoveAt(0);
        Status = "OK";
        RedrawValues();
        DrawAll();
    }

    void RedrawValues()
    {
        var last = history.Count > 0 ? history[^1] : null;
        cpuChart.Value.Text = last == null ? "—" : Format(last.CpuPercent, "%");
        diskChart.Value.Text = last == null ? "—"
            : $"{Format(last.ReadMiBps)} / {Format(last.WriteMiBps)} MiB/s";
        speedChart.Value.Text = last == null || !last.SpeedMiBps.HasValue || last.SpeedMiBps <= 0
            ? "—" : Format(last.SpeedMiBps) + " MiB/s";
        progressChart.Value.Text = last == null ? "—"
            : $"{last.StagePercent:N0}% / {last.BatchPercent:N0}%";
        string statusSuffix = Status == "OK" || Status == "Waiting" ? "" : " · " + Status;
        AutomationProperties.SetName(cpuChart.Root, Localization.T("CPU") + ": " + cpuChart.Value.Text + statusSuffix);
        AutomationProperties.SetName(diskChart.Root, Localization.T("Disk I/O") + ": " + diskChart.Value.Text + statusSuffix);
        AutomationProperties.SetName(speedChart.Root, Localization.T("Conversion speed") + ": " + speedChart.Value.Text + statusSuffix);
        AutomationProperties.SetName(progressChart.Root, Localization.T("Progress") + ": " + progressChart.Value.Text + statusSuffix);
        AutomationProperties.SetName(cpuChart.Canvas,
            Localization.T("CPU history") + " · " + Localization.T("last 90 s") + ": " + cpuChart.Value.Text);
        AutomationProperties.SetName(diskChart.Canvas,
            Localization.T("Disk history") + " · " + Localization.T("last 90 s") + ": " + diskChart.Value.Text);
        AutomationProperties.SetName(speedChart.Canvas,
            Localization.T("Conversion speed history") + " · " + Localization.T("last 90 s") + ": " + speedChart.Value.Text);
        AutomationProperties.SetName(progressChart.Canvas,
            Localization.T("Progress history") + " · " + Localization.T("last 90 s") + ": " + progressChart.Value.Text);
    }

    void DrawAll()
    {
        if (disposed || history.Count == 0)
        {
            foreach (var chart in new[] { cpuChart, diskChart, speedChart, progressChart })
                ClearSeries(chart);
            return;
        }
        DrawChart(cpuChart, p => p.CpuPercent, null, 100.0);
        DrawChart(diskChart, p => p.ReadMiBps, p => p.WriteMiBps, null);
        DrawChart(speedChart, p => p.SpeedMiBps, null, null);
        DrawChart(progressChart, p => p.StagePercent, p => p.BatchPercent, 100.0);
    }

    static void ClearSeries(Chart chart)
    {
        foreach (var line in chart.PrimaryLines) line.Visibility = Visibility.Collapsed;
        foreach (var line in chart.SecondaryLines) line.Visibility = Visibility.Collapsed;
        chart.PrimaryDot.Visibility = Visibility.Collapsed;
        if (chart.SecondaryDot != null) chart.SecondaryDot.Visibility = Visibility.Collapsed;
    }

    void DrawChart(Chart chart, Func<TelemetryHistoryPoint, double?> primary,
        Func<TelemetryHistoryPoint, double?> secondary, double? fixedMax)
    {
        double width = chart.Canvas.ActualWidth, height = chart.Canvas.ActualHeight;
        if (width <= 4 || height <= 2) return;
        double max = fixedMax ?? 0;
        if (!fixedMax.HasValue)
        {
            foreach (var point in history)
            {
                max = Math.Max(max, primary(point) ?? 0);
                if (secondary != null) max = Math.Max(max, secondary(point) ?? 0);
            }
            max = Math.Max(1.0, max * 1.15);
        }
        RenderSeries(chart.Canvas, chart.PrimaryLines, BuildSegments(history, primary, max, width, height),
            chart.PrimaryBrush, 1.6, false, chart.PrimaryDot);
        if (secondary != null)
            RenderSeries(chart.Canvas, chart.SecondaryLines, BuildSegments(history, secondary, max, width, height),
                chart.SecondaryBrush, 1.4, true, chart.SecondaryDot);
    }

    static void RenderSeries(Canvas canvas, List<Polyline> pool, List<List<Point>> segments,
        SolidColorBrush brush, double thickness, bool dashed, Ellipse dot)
    {
        while (pool.Count < segments.Count)
        {
            var line = new Polyline
            {
                Stroke = brush, StrokeThickness = thickness, StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false
            };
            if (dashed) line.StrokeDashArray = new DoubleCollection { 2, 2 };
            pool.Add(line);
            canvas.Children.Add(line);
        }
        for (int i = 0; i < pool.Count; i++)
        {
            if (i < segments.Count)
            {
                var points = new PointCollection();
                foreach (var point in segments[i]) points.Add(point);
                pool[i].Points = points;
                pool[i].Visibility = Visibility.Visible;
            }
            else
            {
                pool[i].Visibility = Visibility.Collapsed;
            }
        }
        int total = 0;
        Point single = default;
        foreach (var segment in segments)
            foreach (var point in segment)
            {
                if (total == 0) single = point;
                total++;
            }
        if (total == 1)
        {
            dot.Visibility = Visibility.Visible;
            Canvas.SetLeft(dot, single.X - dot.Width / 2);
            Canvas.SetTop(dot, single.Y - dot.Height / 2);
        }
        else
        {
            dot.Visibility = Visibility.Collapsed;
        }
    }

    static DateTime? Stamp(TelemetryHistoryPoint point) =>
        DateTimeOffset.TryParse(point.Timestamp, CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var stamp) ? stamp.UtcDateTime : null;

    static List<List<Point>> BuildSegments(List<TelemetryHistoryPoint> points,
        Func<TelemetryHistoryPoint, double?> selector, double max, double width, double height)
    {
        var result = new List<List<Point>>();
        var timed = new List<(TelemetryHistoryPoint Point, DateTime Time)>();
        foreach (var point in points)
        {
            DateTime? stamp = Stamp(point);
            if (stamp.HasValue) timed.Add((point, stamp.Value));
        }
        if (timed.Count == 0) return result;
        DateTime latest = timed[^1].Time;
        DateTime cutoff = latest - HistoryWindow;
        var inWindow = timed.Where(entry => entry.Time >= cutoff).ToList();
        if (inWindow.Count == 0) inWindow.Add(timed[^1]);
        var selected = new List<(TelemetryHistoryPoint Point, DateTime Time)>();
        if (inWindow.Count <= DisplayPointLimit)
        {
            selected.AddRange(inWindow);
        }
        else
        {
            for (int k = 0; k < DisplayPointLimit; k++)
            {
                int index = (int)Math.Round(k * (inWindow.Count - 1) / (double)(DisplayPointLimit - 1));
                selected.Add(inWindow[index]);
            }
        }
        double totalSeconds = selected.Count > 1
            ? (selected[^1].Time - selected[0].Time).TotalSeconds : 0;
        bool useTime = selected.Count > 1 && totalSeconds > 0.05;
        var current = new List<Point>();
        for (int i = 0; i < selected.Count; i++)
        {
            double? value = selector(selected[i].Point);
            if (!value.HasValue)
            {
                if (current.Count > 0)
                {
                    result.Add(current);
                    current = new List<Point>();
                }
                continue;
            }
            double x;
            if (selected.Count == 1) x = width / 2;
            else if (useTime) x = (selected[i].Time - selected[0].Time).TotalSeconds / totalSeconds * width;
            else x = i / (double)(selected.Count - 1) * width;
            double y = height - Math.Clamp(value.Value / max, 0, 1) * (height - 2) - 1;
            current.Add(new Point(x, y));
        }
        if (current.Count > 0) result.Add(current);
        return result;
    }

    public List<TelemetryHistoryPoint> HistorySnapshot()
    {
        return history.Select(p => new TelemetryHistoryPoint
        {
            Timestamp = p.Timestamp, CpuPercent = p.CpuPercent, ReadMiBps = p.ReadMiBps,
            WriteMiBps = p.WriteMiBps, SpeedMiBps = p.SpeedMiBps,
            RemainingSeconds = p.RemainingSeconds, StagePercent = p.StagePercent,
            BatchPercent = p.BatchPercent, Running = p.Running
        }).ToList();
    }

    public void ResetHistory()
    {
        history.Clear();
        Status = "Waiting";
        RedrawValues();
        DrawAll();
    }

    public void Dispose()
    {
        disposed = true;
        Status = "Disposed";
    }
}
