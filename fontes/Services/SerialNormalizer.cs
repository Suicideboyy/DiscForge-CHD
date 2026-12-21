/// <summary>Central serial normalization. The canonical form is four letters, a hyphen
/// and five digits (for example SLUS-20226). Prefixes are intentionally open: any
/// four-letter manufacturer code is accepted, while region/revision/disc serials
/// that differ remain distinct canonicals.</summary>
static class SerialNormalizer
{
    static readonly Regex Candidate = new(
        @"(?<![A-Z0-9])([A-Z]{4})[-_ ]?([0-9]{3})[. _-]?([0-9]{2})(?![A-Z0-9])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool IsCanonical(string serial) =>
        !string.IsNullOrEmpty(serial) && Regex.IsMatch(serial, @"^[A-Z]{4}-[0-9]{5}$");

    /// <summary>Normalize a single unambiguous serial found in text; otherwise empty.</summary>
    public static string Normalize(string text)
    {
        var values = NormalizeAll(text);
        return values.Count == 1 ? values[0] : "";
    }

    /// <summary>Return distinct canonical serials in source order.</summary>
    public static List<string> NormalizeAll(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Candidate.Matches(text.ToUpperInvariant()))
        {
            string canonical = match.Groups[1].Value + "-" + match.Groups[2].Value + match.Groups[3].Value;
            if (seen.Add(canonical)) result.Add(canonical);
        }
        return result;
    }
}
