using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.System;

/// <summary>Owned foreground window over the main window: enlarged cover on the
/// left (200% default, aspect preserved, scrollable), prominent title and a
/// multi-column metadata grid on the right using already loaded content with
/// no new online requests.</summary>
sealed class CoverViewerWindow : Window
{
    const int GWLP_HWNDPARENT = -8;
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr newLong);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);

    readonly int naturalWidth, naturalHeight;
    readonly GameInfo info;
    readonly ScrollViewer imageScroll;
    readonly Image image;
    readonly TextBlock zoomText;
    readonly TextBlock titleText;
    readonly Grid metaGrid;
    readonly List<FrameworkElement> metaCells = new();
    readonly KeyboardAccelerator escapeAccelerator;
    bool closed;
    int metaColumns = -1;

    public bool ClosedForTest => closed;
    public double ImageWidthForTest => image.Width;
    public double ImageHeightForTest => image.Height;
    public double ZoomForTest => CoverViewerInfo.DefaultZoom;
    public string ZoomTextForTest => zoomText.Text;
    public int ImagePixelWidthForTest => image.Source is BitmapImage bitmap ? bitmap.PixelWidth : -1;
    public int MetadataRowCountForTest { get; }
    public int MetadataCellCountForTest => metaCells.Count;
    public int MetadataColumnCountForTest => metaGrid.ColumnDefinitions.Count;
    public bool ImageScrollableForTest =>
        imageScroll.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled
        && imageScroll.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled;
    public double ScrollableWidthForTest => imageScroll.ScrollableWidth;
    public double ScrollableHeightForTest => imageScroll.ScrollableHeight;
    public string TitleTextForTest => titleText.Text;
    public bool FitControlRemovedForTest => !HasTextContaining((FrameworkElement)Content, "Fit to window")
        && !HasTextContaining((FrameworkElement)Content, "Ajustar à janela");
    public int EscapeAcceleratorCountForTest => escapeAccelerator == null ? 0 : 1;
    public IntPtr OwnerHandleForTest { get; private set; }

    static bool HasTextContaining(DependencyObject root, string text)
    {
        if (root == null || string.IsNullOrEmpty(text)) return false;
        if (root is TextBlock block && (block.Text ?? "").Contains(text, StringComparison.OrdinalIgnoreCase))
            return true;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            if (HasTextContaining(VisualTreeHelper.GetChild(root, i), text)) return true;
        return false;
    }

    public CoverViewerWindow(Window owner, GameInfo info, byte[] coverBytes, int width, int height, string format)
    {
        this.info = info ?? new GameInfo();
        naturalWidth = width > 0 ? width : 1;
        naturalHeight = height > 0 ? height : 1;
        string gameTitle = string.IsNullOrWhiteSpace(this.info.Title)
            ? Localization.T("Cover viewer") : this.info.Title.Trim();
        Title = gameTitle + " — " + Localization.T("Cover viewer");

        var root = new Grid
        {
            Background = VisualTheme.Canvas,
            RequestedTheme = ElementTheme.Dark,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }
            }
        };

        // Compact header: viewer caption and close action. The game title itself
        // is displayed prominently in the metadata panel.
        var header = new Grid { ColumnSpacing = 10, Padding = new Thickness(16, 10, 16, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var viewerHeading = AppIcons.Row(AppGlyph.Game, Localization.T("Cover viewer"),
            VisualTheme.Muted, AppIcons.SizeStandard, 11.5, true);
        viewerHeading.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(viewerHeading);
        var closeButton = new Button
        {
            MinHeight = 30, Padding = new Thickness(10, 3, 10, 3)
        };
        VisualTheme.Secondary(closeButton);
        AppIcons.SetButton(closeButton, AppGlyph.Close, Localization.T("Close"), VisualTheme.Ink,
            AppIcons.SizeSmall);
        AutomationProperties.SetName(closeButton, Localization.T("Close"));
        ToolTipService.SetToolTip(closeButton, Localization.T("Close"));
        closeButton.Click += (_, _) => Close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        root.Children.Add(header);

        var body = new Grid { ColumnSpacing = 12, Padding = new Thickness(16, 4, 16, 14) };
        body.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1.1, GridUnitType.Star), MinWidth = 260
        });
        body.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 300
        });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Left: enlarged cover with preserved aspect ratio and scroll.
        var imageCard = new Grid
        {
            Background = VisualTheme.Inset,
            BorderBrush = VisualTheme.Outline,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(VisualTheme.RadiusMedium),
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        var display = CoverViewerInfo.DisplaySize(naturalWidth, naturalHeight);
        image = BuildImage(coverBytes, display.Width, display.Height);
        imageScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Auto,
            ZoomMode = ZoomMode.Disabled,
            Background = VisualTheme.Inset,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Top,
            Content = image,
            Padding = new Thickness(4)
        };
        AutomationProperties.SetName(imageScroll, Localization.T("Game cover"));
        imageCard.Children.Add(imageScroll);
        zoomText = VisualTheme.Meta("200% · " + naturalWidth + " × " + naturalHeight);
        zoomText.HorizontalAlignment = HorizontalAlignment.Center;
        zoomText.Margin = new Thickness(0, 4, 0, 6);
        Grid.SetRow(zoomText, 1);
        imageCard.Children.Add(zoomText);
        body.Children.Add(imageCard);

        // Right: prominent title/subtitle and multi-column metadata grid.
        var detailsCard = new Grid
        {
            Background = VisualTheme.Surface,
            BorderBrush = VisualTheme.Outline,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(VisualTheme.RadiusMedium)
        };
        var detailsScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            VerticalScrollMode = ScrollMode.Auto,
            Padding = new Thickness(16, 14, 16, 16)
        };
        var detailsStack = new StackPanel { Spacing = 10 };
        titleText = VisualTheme.Text(gameTitle, 22, true);
        titleText.FontWeight = FontWeights.Bold;
        titleText.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetName(titleText, gameTitle);
        detailsStack.Children.Add(titleText);

        string subtitle = string.Join(" · ", new[]
        {
            !string.IsNullOrWhiteSpace(this.info.Serial) ? this.info.Serial : this.info.OriginalSerial,
            this.info.System, this.info.Region
        }.Where(v => !string.IsNullOrWhiteSpace(v)));
        if (subtitle.Length > 0)
        {
            var subtitleText = VisualTheme.Meta(subtitle);
            subtitleText.FontSize = 12.5;
            detailsStack.Children.Add(subtitleText);
        }
        var sectionLabel = AppIcons.Row(AppGlyph.Info, Localization.T("Game information"),
            VisualTheme.Muted, AppIcons.SizeSmall, 10.5, true);
        sectionLabel.Margin = new Thickness(0, 4, 0, 0);
        detailsStack.Children.Add(sectionLabel);

        metaGrid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        var rows = CoverViewerInfo.BuildRows(this.info);
        MetadataRowCountForTest = rows.Count;
        foreach (var (labelKey, value) in rows)
        {
            if (labelKey == "Title") continue; // displayed prominently above
            var cell = new Border
            {
                Background = VisualTheme.Inset,
                BorderBrush = VisualTheme.Outline,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 5),
                Child = BuildCell(labelKey, value)
            };
            metaCells.Add(cell);
            metaGrid.Children.Add(cell);
        }
        metaGrid.SizeChanged += (_, _) => ReflowMetadata(metaGrid.ActualWidth);
        metaGrid.Loaded += (_, _) => ReflowMetadata(metaGrid.ActualWidth);
        detailsStack.Children.Add(metaGrid);
        detailsScroll.Content = detailsStack;
        detailsCard.Children.Add(detailsScroll);
        Grid.SetColumn(detailsCard, 1);
        body.Children.Add(detailsCard);
        ReflowMetadata(520);

        escapeAccelerator = new KeyboardAccelerator
        {
            Key = VirtualKey.Escape, ScopeOwner = root
        };
        root.KeyboardAccelerators.Add(escapeAccelerator);
        escapeAccelerator.Invoked += (_, args) =>
        {
            args.Handled = true;
            Close();
        };
        root.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape)
            {
                args.Handled = true;
                Close();
            }
        };

        Content = root;
        imageScroll.SizeChanged += (_, _) => ApplyDisplaySize();
        Closed += (_, _) => closed = true;
        ApplyDisplaySize();
        SizeAndCenter(naturalWidth, naturalHeight, format);
    }

    StackPanel BuildCell(string labelKey, string value)
    {
        var stack = new StackPanel { Spacing = 1 };
        var label = VisualTheme.Label(Localization.T(labelKey));
        label.TextWrapping = TextWrapping.Wrap;
        var text = VisualTheme.Text(value, 12.5);
        text.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(label);
        stack.Children.Add(text);
        return stack;
    }

    void ReflowMetadata(double width)
    {
        if (width <= 0) width = 520;
        int columns = CoverViewerInfo.GridColumns(width);
        if (columns == metaColumns) return;
        metaColumns = columns;
        metaGrid.ColumnDefinitions.Clear();
        for (int i = 0; i < columns; i++)
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.RowDefinitions.Clear();
        int rows = (metaCells.Count + columns - 1) / Math.Max(1, columns);
        for (int i = 0; i < rows; i++)
            metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < metaCells.Count; i++)
        {
            Grid.SetRow(metaCells[i], i / columns);
            Grid.SetColumn(metaCells[i], i % columns);
        }
    }

    Image BuildImage(byte[] bytes, double displayWidth, double displayHeight)
    {
        var bitmap = new BitmapImage();
        if (bytes != null && bytes.Length > 0)
        {
            try
            {
                using var stream = new MemoryStream(bytes);
                using var ra = stream.AsRandomAccessStream();
                bitmap.SetSource(ra);
            }
            catch (Exception) { }
        }
        var result = new Image
        {
            Source = bitmap,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Width = displayWidth,
            Height = displayHeight
        };
        AutomationProperties.SetName(result, Localization.T("Game cover"));
        return result;
    }

    void ApplyDisplaySize()
    {
        var size = CoverViewerInfo.DisplaySize(naturalWidth, naturalHeight);
        image.Width = size.Width;
        image.Height = size.Height;
        image.Stretch = Stretch.Uniform;
        zoomText.Text = Math.Round(size.Scale * 100) + "% · " + naturalWidth + " × " + naturalHeight;
    }

    void SizeAndCenter(int width, int height, string format)
    {
        try
        {
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            int workW = Math.Max(760, area.WorkArea.Width);
            int workH = Math.Max(520, area.WorkArea.Height);
            int w = Math.Clamp(Math.Max(width * 2 + 520, 1120), 760, workW);
            int h = Math.Clamp(Math.Max(height * 2 + 140, 700), 520, workH);
            AppWindow.Resize(new SizeInt32(w, h));
            int x = area.WorkArea.X + Math.Max(0, (area.WorkArea.Width - w) / 2);
            int y = area.WorkArea.Y + Math.Max(0, (area.WorkArea.Height - h) / 2);
            AppWindow.Move(new PointInt32(x, y));
        }
        catch (Exception) { }
    }

    public void ShowOwned(Window owner)
    {
        try
        {
            IntPtr ownerHwnd = WinRT.Interop.WindowNative.GetWindowHandle(owner);
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            OwnerHandleForTest = ownerHwnd;
            if (ownerHwnd != IntPtr.Zero && hwnd != IntPtr.Zero)
                SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, ownerHwnd);
            Activate();
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        }
        catch (Exception)
        {
            try { Activate(); } catch (Exception) { }
        }
    }

    internal async Task SaveSnapshotAsync(string path)
    {
        try
        {
            await Task.Delay(80);
            var root = Content as FrameworkElement;
            if (root == null) return;
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(root);
            var pixels = await bitmap.GetPixelsAsync();
            using var output = File.Create(path);
            using var stream = output.AsRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels.ToArray());
            await encoder.FlushAsync();
        }
        catch (Exception) { }
    }

    internal void ResizeForTest(int width, int height)
    {
        try { AppWindow.Resize(new SizeInt32(Math.Max(600, width), Math.Max(420, height))); }
        catch (Exception) { }
    }

    internal void InvokeEscapeForTest() => Close();
    internal bool EscapeWiredForTest => escapeAccelerator != null && escapeAccelerator.Key == VirtualKey.Escape;
}
