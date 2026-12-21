using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

/// <summary>Centralized vector icon font, glyphs, optical sizes and alignment.
/// Uses Segoe Fluent Icons with Segoe MDL2 Assets fallback and never clips a
/// glyph inside a smaller box; icons stay paired with text labels.</summary>
enum AppGlyph
{
    Conversion = 0xE8AB,
    Settings = 0xE713,
    About = 0xE946,
    Files = 0xE8B7,
    Folder = 0xE8B7,
    Add = 0xE710,
    Game = 0xE8B9,
    Processing = 0xE768,
    Log = 0xE8A5,
    Telemetry = 0xE9D2,
    Play = 0xE768,
    Pause = 0xE769,
    Stop = 0xE71A,
    OpenFile = 0xE8E5,
    Refresh = 0xE72C,
    Retry = 0xE72C,
    Save = 0xE74E,
    Delete = 0xE74D,
    Copy = 0xE8C8,
    Export = 0xE896,
    Maximize = 0xE7C3,
    Restore = 0xE7C3,
    Success = 0xE73E,
    Warning = 0xE7BA,
    Error = 0xE783,
    Info = 0xE946,
    Close = 0xE711
}

static class AppIcons
{
    public const double SizeSmall = 12;
    public const double SizeStandard = 14;
    public const double SizeAction = 15;
    public const double SizeHeading = 16;
    public const double SizeNav = 15;

    public static readonly string IconFontFamilyName = ResolveFontFamily(File.Exists);

    static string ResolveFontFamily(Func<string, bool> exists)
    {
        string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (string.IsNullOrEmpty(fonts)) fonts = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        try
        {
            if (exists(Path.Combine(fonts, "SegoeIcons.ttf"))) return "Segoe Fluent Icons";
            if (exists(Path.Combine(fonts, "segmdl2.ttf"))) return "Segoe MDL2 Assets";
        }
        catch (Exception) { }
        return "Segoe Fluent Icons";
    }

    public static string ResolveFontFamilyForTest(Func<string, bool> exists) => ResolveFontFamily(exists);

    /// <summary>Uniform square icon slot in logical DIPs, rounded for crisp DPI
    /// rendering and always larger than the glyph size to avoid cropping.</summary>
    public static double BoxFor(double fontSize, double rasterizationScale = 1.0)
    {
        double scale = rasterizationScale > 0 && double.IsFinite(rasterizationScale) ? rasterizationScale : 1.0;
        double logical = Math.Ceiling(Math.Max(18, fontSize + 5));
        double physical = Math.Ceiling(logical * scale);
        return physical / scale;
    }

    public static FontIcon Create(AppGlyph glyph, double size = SizeStandard,
        SolidColorBrush brush = null, bool strong = false)
    {
        double box = BoxFor(size);
        var icon = new FontIcon
        {
            Glyph = char.ConvertFromUtf32((int)glyph),
            FontFamily = new FontFamily(IconFontFamilyName),
            FontSize = size,
            Foreground = brush ?? VisualTheme.Ink,
            Width = box,
            Height = box,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true,
            IsTextScaleFactorEnabled = false,
            Tag = "DiscForgeIcon"
        };
        if (strong) icon.FontWeight = FontWeights.SemiBold;
        return icon;
    }

    public static StackPanel Row(AppGlyph glyph, string text, SolidColorBrush brush = null,
        double iconSize = SizeAction, double textSize = 12.5, bool strong = false)
    {
        SolidColorBrush ink = brush ?? VisualTheme.Ink;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = Create(glyph, iconSize, ink);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(icon);
        var caption = VisualTheme.Text(text, textSize, strong);
        caption.Foreground = ink;
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(caption);
        return row;
    }

    public static void SetButton(Button button, AppGlyph glyph, string text,
        SolidColorBrush brush = null, double iconSize = SizeAction)
    {
        button.Content = Row(glyph, text, brush, iconSize);
        AutomationProperties.SetName(button, text);
    }

    public static string ContentText(object content)
    {
        if (content is string text) return text;
        if (content is TextBlock block) return block.Text ?? "";
        if (content is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                string found = child switch
                {
                    TextBlock tb => tb.Text ?? "",
                    ContentControl cc => ContentText(cc.Content),
                    Panel p => ContentText(p),
                    _ => ""
                };
                if (found.Length > 0) return found;
            }
        }
        if (content is ContentControl control) return ContentText(control.Content);
        return "";
    }

    public static string ButtonText(Button button) => ContentText(button?.Content);

    public static string GlyphText(FontIcon icon) => icon?.Glyph ?? "";
}
