/// <summary>Pure metadata/fitting helpers for the enlarged cover viewer.
/// Only already-loaded GameInfo fields are used; no online query or local path
/// is exposed in the viewer.</summary>
static class CoverViewerInfo
{
    public const double DefaultZoom = 2.0;

    public static List<(string LabelKey, string Value)> BuildRows(GameInfo info)
    {
        var rows = new List<(string, string)>();
        if (info == null) return rows;
        void Add(string labelKey, string value)
        {
            string text = (value ?? "").Trim().TrimEnd('.');
            if (text.Length > 0) rows.Add((labelKey, text));
        }
        Add("Title", info.Title);
        Add("Serial", !string.IsNullOrWhiteSpace(info.Serial) ? info.Serial : info.OriginalSerial);
        Add("Platform", info.System);
        Add("Region", info.Region);
        Add("Volume label", info.VolumeLabel);
        Add("Released", info.ReleaseDate);
        Add("Year", info.Year);
        Add("Developer", info.Developer);
        Add("Publisher", info.Publisher);
        Add("Languages", info.Languages);
        Add("Media type", info.Type);
        Add("Revision", info.Revision);
        Add("Disc", info.DiscNumber);
        Add("Genre", info.Genre);
        Add("Metadata source", info.MetadataProvider);
        Add("Confidence", info.MetadataConfidence);
        Add("Cover source", info.CoverProvider);
        Add("Status", info.Status);
        Add("Current format", info.CurrentFormat);
        Add("Source format", info.SourceFormat);
        if (info.SourceSize > 0) Add("Original size", FormatSize(info.SourceSize));
        if (info.CurrentSize > 0) Add("CHD size", FormatSize(info.CurrentSize));
        return rows;
    }

    public static string FormatSize(long bytes) => bytes <= 0 ? "—"
        : (bytes / 1048576d).ToString("N2", Localization.IsPortuguese
            ? CultureInfo.GetCultureInfo("pt-BR") : CultureInfo.GetCultureInfo("en-US")) + " MiB";

    /// <summary>Enlarged cover dimensions: default 200% of the natural image,
    /// preserving the original aspect ratio exactly.</summary>
    public static (double Width, double Height, double Scale) DisplaySize(int naturalWidth,
        int naturalHeight, double zoom = DefaultZoom)
    {
        double width = Math.Max(1, naturalWidth);
        double height = Math.Max(1, naturalHeight);
        double scale = zoom > 0 && double.IsFinite(zoom) ? zoom : DefaultZoom;
        return (width * scale, height * scale, scale);
    }

    public static int GridColumns(double availableWidth) =>
        availableWidth >= 480 ? 3 : availableWidth >= 300 ? 2 : 1;
}
