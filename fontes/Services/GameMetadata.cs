enum LookupStatus
{
    Identified,
    IdentifiedTitle,
    Approximate,
    Ambiguous,
    NotFound,
    Offline,
    Timeout,
    RateLimited,
    Unavailable,
    InvalidResponse,
    Disabled,
    Cancelled
}

sealed record GameQuery(string Serial, string Platform, string Title, string Region = "");

sealed class GameMetadata
{
    public string Title = "";
    public string Serial = "";
    public string OriginalSerial = "";
    public string Platform = "";
    public string Region = "";
    public string MediaType = "";
    public string ReleaseDate = "";
    public string Year = "";
    public string Languages = "";
    public string Revision = "";
    public string DiscNumber = "";
    public string Developer = "";
    public string Publisher = "";
    public string Genre = "";
    public string CoverUrl = "";
    public string Provider = "";
    public string SourceUrl = "";
    public string Confidence = "";
    public string VolumeLabel = "";
}

sealed record LookupCandidate(string Title, string Serial, string Region, string SourceUrl);

sealed class LookupResult
{
    public LookupStatus Status;
    public GameMetadata Metadata;
    public List<LookupCandidate> Candidates = new();
    public string Detail = "";
    public TimeSpan? RetryAfter;
    public bool FromCache;
}

static class TitleNormalizer
{
    static readonly Regex Extension = new(
        @"(?i)\.(?:zip|rar|7z|chd|iso|bin|cue|img|gz|bz2|xz)$", RegexOptions.Compiled);
    static readonly Regex LeadingTag = new(
        @"(?i)^\[(?:[a-z]{2}(?:\s+[\d.]+)?|T-En[^\]]*)\]\s*", RegexOptions.Compiled);
    static readonly Regex TrailingTag = new(
        @"(?i)\s*[\(\[]\s*(?:usa|europe|japan|asia|korea|australia|canada|brazil|france|germany|spain|italy|"
        + @"disc\s*\d+(?:\s*of\s*\d+)?|cd\s*\d+|v\d+(?:\.\d+)+|rev\.?\s*\d+|en(?:,[a-z]{2})+|"
        + @"t-en[^\)\]]*|beta|demo|proto|promo|sample|unl|translated)[^\)\]]*[\)\]]", RegexOptions.Compiled);

    public static string CleanInputTitle(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string leaf = "";
        try { leaf = Path.GetFileName(text); } catch (Exception) { leaf = text; }
        leaf = Extension.Replace(leaf ?? "", "");
        leaf = LeadingTag.Replace(leaf, "");
        leaf = TrailingTag.Replace(leaf, " ");
        leaf = Regex.Replace(leaf, @"\s+", " ").Trim();
        return leaf;
    }

    public static string Key(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var builder = new StringBuilder(text.Length);
        foreach (char ch in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsLetterOrDigit(ch)) builder.Append(char.ToUpperInvariant(ch));
        }
        return builder.ToString();
    }

    public static double Similarity(string left, string right)
    {
        string a = Key(left), b = Key(right);
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1;
        int max = Math.Max(a.Length, b.Length);
        if (max > 160) max = 160;
        if (a.Length > 160) a = a[..160];
        if (b.Length > 160) b = b[..160];
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return 1.0 - (double)previous[b.Length] / max;
    }
}
