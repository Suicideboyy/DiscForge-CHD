using Microsoft.UI.Xaml.Media;
using Windows.UI;

/// <summary>Shared dark violet design system, metrics and control roles.</summary>
static class VisualTheme
{
    static readonly Windows.UI.ViewManagement.AccessibilitySettings accessibility = new();
    static readonly Windows.UI.ViewManagement.UISettings uiSettings = new();

    public static bool HighContrast => accessibility.HighContrast || SimulateHighContrastForDiagnostics;
    /// <summary>Diagnostics-only rendering simulation; never changes Windows settings.</summary>
    internal static bool SimulateHighContrastForDiagnostics;
    public static bool AnimationsEnabled => uiSettings.AnimationsEnabled;

    // Semantic tokens: refined dark violet palette for DiscForge CHD P1.0.1.
    // High contrast resolves every token to a live Windows system colour.
    public const string CanvasName = "Canvas";
    public const string SurfaceName = "Surface";
    public const string SurfaceHighName = "SurfaceHigh";
    public const string InsetName = "Inset";
    public const string OutlineName = "Outline";
    public const string InkName = "Ink";
    public const string MutedName = "Muted";
    public const string AccentName = "Accent";
    public const string AccentDeepName = "AccentDeep";
    public const string AccentSoftName = "AccentSoft";
    public const string TealName = "Teal";
    public const string SuccessName = "Success";
    public const string WarningName = "Warning";
    public const string DangerFillName = "DangerFill";
    public const string DangerTextName = "DangerText";

    static Color SystemColor(Windows.UI.ViewManagement.UIColorType type) =>
        uiSettings.GetColorValue(type);

    internal static Color NormalTokenColor(string name) => name switch
    {
        CanvasName => Color.FromArgb(255, 12, 11, 20),
        SurfaceName => Color.FromArgb(255, 21, 20, 34),
        SurfaceHighName => Color.FromArgb(255, 31, 29, 50),
        InsetName => Color.FromArgb(255, 16, 15, 27),
        OutlineName => Color.FromArgb(255, 47, 44, 72),
        InkName => Color.FromArgb(255, 244, 242, 255),
        MutedName => Color.FromArgb(255, 176, 171, 203),
        AccentName => Color.FromArgb(255, 167, 139, 250),
        AccentDeepName => Color.FromArgb(255, 124, 77, 255),
        AccentSoftName => Color.FromArgb(255, 41, 34, 74),
        TealName => Color.FromArgb(255, 94, 234, 212),
        SuccessName => Color.FromArgb(255, 74, 222, 128),
        WarningName => Color.FromArgb(255, 251, 191, 36),
        DangerFillName => Color.FromArgb(255, 74, 29, 45),
        DangerTextName => Color.FromArgb(255, 248, 113, 113),
        _ => Color.FromArgb(255, 244, 242, 255)
    };

    internal static Windows.UI.ViewManagement.UIColorType HighContrastType(string name) => name switch
    {
        CanvasName or SurfaceName or SurfaceHighName or InsetName or AccentSoftName =>
            Windows.UI.ViewManagement.UIColorType.Background,
        OutlineName or InkName or MutedName or AccentName or AccentDeepName or TealName
            or SuccessName or WarningName or DangerFillName or DangerTextName =>
            Windows.UI.ViewManagement.UIColorType.Foreground,
        _ => Windows.UI.ViewManagement.UIColorType.Foreground
    };

    internal static Color TokenColor(string name, bool highContrast) =>
        highContrast ? SystemColor(HighContrastType(name)) : NormalTokenColor(name);

    public static readonly string[] SemanticTokenNames =
    {
        CanvasName, SurfaceName, SurfaceHighName, InsetName, OutlineName, InkName, MutedName,
        AccentName, AccentDeepName, AccentSoftName, TealName, SuccessName, WarningName,
        DangerFillName, DangerTextName
    };

    /// <summary>Self-check used by diagnostics: every token resolves to a system high-contrast colour.</summary>
    public static bool VerifyHighContrastMapping(out string detail)
    {
        var allowed = new HashSet<Windows.UI.ViewManagement.UIColorType>
        {
            Windows.UI.ViewManagement.UIColorType.Background,
            Windows.UI.ViewManagement.UIColorType.Foreground
        };
        foreach (string name in SemanticTokenNames)
        {
            var type = HighContrastType(name);
            if (!allowed.Contains(type))
            {
                detail = "Token " + name + " maps outside system high-contrast colours: " + type;
                return false;
            }
            if (TokenColor(name, true) != SystemColor(type))
            {
                detail = "Token " + name + " did not resolve to the system high-contrast colour.";
                return false;
            }
        }
        detail = "all semantic tokens map to live system colours";
        return true;
    }

    /// <summary>WCAG relative-luminance contrast check for key palette pairs.</summary>
    public static bool VerifyPaletteContrast(out string detail)
    {
        static double Channel(byte value)
        {
            double v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        static double Ratio(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }
        var pairs = new (string Name, string Foreground, string Background, double Minimum)[]
        {
            ("Ink/Canvas", InkName, CanvasName, 4.5),
            ("Ink/Surface", InkName, SurfaceName, 4.5),
            ("Muted/Surface", MutedName, SurfaceName, 4.5),
            ("Muted/Inset", MutedName, InsetName, 4.5),
            ("Accent/Surface", AccentName, SurfaceName, 4.5),
            ("Accent/AccentSoft", AccentName, AccentSoftName, 4.5),
            ("Teal/Surface", TealName, SurfaceName, 4.5),
            ("Success/Surface", SuccessName, SurfaceName, 4.5),
            ("Success/Inset", SuccessName, InsetName, 4.5),
            ("Warning/Surface", WarningName, SurfaceName, 4.5),
            ("Warning/Inset", WarningName, InsetName, 4.5),
            ("DangerText/Surface", DangerTextName, SurfaceName, 4.5),
            ("DangerText/Inset", DangerTextName, InsetName, 4.5),
            ("Ink/Inset", InkName, InsetName, 4.5),
            ("Ink/SurfaceHigh", InkName, SurfaceHighName, 4.5),
            ("White/AccentDeep", "White", AccentDeepName, 4.5),
            ("White/DangerFill", "White", DangerFillName, 4.5)
        };
        foreach (var pair in pairs)
        {
            Color fg = pair.Foreground == "White" ? Color.FromArgb(255, 255, 255, 255)
                : NormalTokenColor(pair.Foreground);
            Color bg = NormalTokenColor(pair.Background);
            double ratio = Ratio(fg, bg);
            if (ratio < pair.Minimum)
            {
                detail = $"{pair.Name} contrast {ratio:F2} < {pair.Minimum:F1}";
                return false;
            }
        }
        detail = "all key dark-theme text pairs meet WCAG 4.5:1";
        return true;
    }

    static SolidColorBrush From(string name) => new(TokenColor(name, HighContrast));
    static SolidColorBrush SystemBrush(Windows.UI.ViewManagement.UIColorType type) => new(SystemColor(type));

    public static SolidColorBrush Canvas => From(CanvasName);
    public static SolidColorBrush Surface => From(SurfaceName);
    public static SolidColorBrush SurfaceHigh => From(SurfaceHighName);
    public static SolidColorBrush Inset => From(InsetName);
    public static SolidColorBrush Outline => From(OutlineName);
    public static SolidColorBrush Ink => From(InkName);
    public static SolidColorBrush Muted => From(MutedName);
    public static SolidColorBrush Accent => From(AccentName);
    public static SolidColorBrush AccentDeep => From(AccentDeepName);
    public static SolidColorBrush AccentSoft => From(AccentSoftName);
    public static SolidColorBrush Teal => From(TealName);
    public static SolidColorBrush Success => From(SuccessName);
    public static SolidColorBrush Warning => From(WarningName);
    public static SolidColorBrush DangerFill => From(DangerFillName);
    public static SolidColorBrush DangerText => From(DangerTextName);
    public static SolidColorBrush White => HighContrast ? SystemBrush(Windows.UI.ViewManagement.UIColorType.Foreground)
        : Brush(255, 255, 255);
    public static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromArgb(255, r, g, b));

    // Metrics
    public const double GapXS = 4, GapS = 8, GapM = 12, GapL = 16, GapXL = 20;
    public const double ControlSmall = 32, ControlNormal = 36;
    public const double RadiusSmall = 10, RadiusMedium = 12, RadiusLarge = 16;
    public static CornerRadius Tiny => new(8);
    public static CornerRadius XL => new(RadiusLarge);

    static readonly Dictionary<string, Style> roles = new();

    static Style Role(string key, SolidColorBrush fill, SolidColorBrush ink,
        SolidColorBrush border, double stroke, double? minimum = ControlNormal)
    {
        if (roles.TryGetValue(key, out var cached)) return cached;
        var style = new Style { TargetType = typeof(Button) };
        if (minimum.HasValue)
            style.Setters.Add(new Setter { Property = Control.MinHeightProperty, Value = minimum.Value });
        if (fill != null)
            style.Setters.Add(new Setter { Property = Control.BackgroundProperty, Value = fill });
        if (ink != null)
            style.Setters.Add(new Setter { Property = Control.ForegroundProperty, Value = ink });
        if (border != null)
            style.Setters.Add(new Setter { Property = Control.BorderBrushProperty, Value = border });
        style.Setters.Add(new Setter { Property = Control.BorderThicknessProperty, Value = new Thickness(stroke) });
        style.Setters.Add(new Setter { Property = Control.CornerRadiusProperty, Value = new CornerRadius(9) });
        style.Setters.Add(new Setter { Property = Control.FontSizeProperty, Value = 12.5 });
        roles[key] = style;
        return style;
    }

    public static void Primary(Button button)
    {
        if (HighContrast) { button.Style = null; return; }
        button.Style = Role("primary", AccentDeep, White, null, 0);
    }

    public static void Secondary(Button button)
    {
        if (HighContrast) { button.Style = null; return; }
        button.Style = Role("secondary", SurfaceHigh, Ink, Outline, 1);
    }

    public static void Subtle(Button button)
    {
        if (HighContrast) { button.Style = null; return; }
        button.Style = Role("subtle", Surface, Muted, Outline, 1);
    }

    public static void Destructive(Button button)
    {
        if (HighContrast) { button.Style = null; return; }
        button.Style = Role("destructive", DangerFill, White, DangerText, 1);
    }

    public static void Quiet(Button button)
    {
        if (HighContrast) { button.Style = null; return; }
        button.Style = Role("quiet", AccentSoft, Accent, null, 0, minimum: null);
    }

    /// <summary>Profile chip button with a clear selected state (not colour only).</summary>
    public static void Chip(Button button, bool selected)
    {
        if (HighContrast)
        {
            button.Style = null;
            button.BorderThickness = new Thickness(selected ? 2 : 1);
            button.BorderBrush = Ink;
            button.FontWeight = selected
                ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            return;
        }
        button.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        button.Style = selected
            ? Role("chip-selected", AccentSoft, Ink, Accent, 1.5, minimum: 38)
            : Role("chip", SurfaceHigh, Ink, Outline, 1, minimum: 38);
    }

    /// <summary>Top navigation pill; selected state uses accent surface + text emphasis.</summary>
    public static void Nav(Button button, bool selected)
    {
        if (HighContrast)
        {
            button.Style = null;
            button.BorderThickness = new Thickness(0, 0, 0, selected ? 3 : 0);
            button.BorderBrush = Ink;
            button.FontWeight = selected
                ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            return;
        }
        button.FontWeight = selected
            ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        button.Style = selected
            ? Role("nav-selected", AccentSoft, Ink, Accent, 1, minimum: 32)
            : Role("nav", Surface, Muted, null, 0, minimum: 32);
    }

    public static TextBlock Text(string value, double size = 13, bool strong = false)
    {
        return new TextBlock
        {
            Text = value,
            FontSize = size,
            Foreground = Ink,
            FontWeight = strong ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap
        };
    }

    public static TextBlock PageTitle(string value) => Text(value, 20, true);
    public static TextBlock SectionTitle(string value) => Text(value, 14, true);
    public static TextBlock Label(string value)
    {
        var text = Text(value, 10.5, true);
        text.Foreground = Muted;
        return text;
    }
    public static TextBlock Meta(string value)
    {
        var text = Text(value, 11.5);
        text.Foreground = Muted;
        return text;
    }

    public static Border Card(UIElement content, int padding = 20) => Card(content, padding, XL);

    public static Border Card(UIElement content, int padding, CornerRadius radius)
    {
        return new Border
        {
            Background = Surface,
            BorderBrush = Outline,
            BorderThickness = new Thickness(1),
            CornerRadius = radius,
            Padding = new Thickness(padding),
            Child = content
        };
    }

    public static StackPanel Section(string number, string title)
    {
        var body = new StackPanel { Spacing = 12 };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (number.Length > 0)
        {
            var marker = Text(number, 11, true);
            marker.Foreground = Accent;
            heading.Children.Add(new Border
            {
                Background = AccentSoft, CornerRadius = Tiny,
                Padding = new Thickness(8, 5, 8, 5), Child = marker
            });
        }
        var name = SectionTitle(Localization.T(title));
        name.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(name);
        body.Children.Add(heading);
        return body;
    }

    public static Grid Pair(FrameworkElement first, FrameworkElement second)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        first.HorizontalAlignment = second.HorizontalAlignment = HorizontalAlignment.Stretch;
        grid.Children.Add(first);
        Grid.SetColumn(second, 1);
        grid.Children.Add(second);
        return grid;
    }

    public static void Progress(ModernProgressBar bar, SolidColorBrush fill)
    {
        bar.Height = 8;
        bar.MinHeight = 8;
        bar.SetBrush(fill);
    }
}
