/// <summary>Parser for PSX Data Center public per-serial pages and regional title
/// index pages. Only bounded HTML responses are parsed; the service never persists
/// this data and never executes provider content.</summary>
static class PsxDataCenterProvider
{
    public const string Origin = "https://psxdatacenter.com";
    public const string ProviderName = "PSX Data Center";
    public const int MaxPageBytes = 1_000_000;
    public const int MaxIndexBytes = 2_000_000;
    static readonly string[] LanguageNames =
    {
        "English", "French", "German", "Spanish", "Italian", "Japanese", "Portuguese", "Dutch",
        "Swedish", "Danish", "Norwegian", "Finnish", "Russian", "Polish", "Korean", "Chinese",
        "Arabic", "Czech", "Greek", "Hungarian", "Turkish"
    };

    public static string SerialUrl(string serial, string platform) => platform == "PS2"
        ? Origin + "/psx2/games2/" + Uri.EscapeDataString(serial) + ".html"
        : Origin + "/games/" + Uri.EscapeDataString(serial) + ".html";

    public static bool TryRegionIndexUrl(string platform, string region, out string url)
    {
        string suffix = region switch
        {
            "NTSC-U" => "ulist",
            "PAL" => "plist",
            "NTSC-J" => "jlist",
            _ => ""
        };
        if (suffix.Length == 0) { url = ""; return false; }
        url = platform == "PS2" ? Origin + "/psx2/" + suffix + "2.html" : Origin + "/" + suffix + ".html";
        return true;
    }

    public static string DecodeHtml(byte[] bytes, string contentType)
    {
        if (bytes == null || bytes.Length == 0) return "";
        Encoding encoding = null;
        string charset = "";
        if (!string.IsNullOrWhiteSpace(contentType))
        {
            var match = Regex.Match(contentType, @"(?i)charset\s*=\s*""?([A-Za-z0-9_\-]+)");
            if (match.Success) charset = match.Groups[1].Value;
        }
        if (charset.Length == 0)
        {
            string head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
            var meta = Regex.Match(head, @"(?i)charset\s*=\s*[""']?([A-Za-z0-9_\-]+)");
            if (meta.Success) charset = meta.Groups[1].Value;
        }
        if (charset.Length > 0)
        {
            try { encoding = Encoding.GetEncoding(charset); } catch (Exception) { }
        }
        if (encoding == null)
        {
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                try { encoding = Encoding.GetEncoding(1252); }
                catch (Exception) { encoding = Encoding.UTF8; }
            }
        }
        return encoding.GetString(bytes);
    }

    static string CleanText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        string text = Regex.Replace(html, @"(?is)<(script|style)\b[^>]*>.*?</\1>", " ");
        text = Regex.Replace(text, @"(?s)<[^>]*>", " ");
        text = WebUtility.HtmlDecode(text).Replace('\u00A0', ' ');
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    static string LabelKey(string label)
    {
        string key = CleanText(label).Trim().TrimEnd(':').ToUpperInvariant();
        return Regex.Replace(key, @"\s+", " ");
    }

    static Dictionary<string, List<string>> ParseFields(string html)
    {
        var fields = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (Match row in Regex.Matches(html, @"(?is)<tr\b[^>]*>((?:(?!<tr\b).)*?)</tr>"))
        {
            var cells = Regex.Matches(row.Groups[1].Value, @"(?is)<t[dh]\b[^>]*>(.*?)</t[dh]>");
            if (cells.Count < 2) continue;
            string key = LabelKey(cells[0].Groups[1].Value);
            if (key.Length == 0 || key.Length > 80) continue;
            var values = new List<string>();
            for (int i = 1; i < cells.Count; i++)
            {
                string value = CleanText(cells[i].Groups[1].Value);
                if (value.Length > 0) values.Add(value);
            }
            if (values.Count == 0) continue;
            if (!fields.TryGetValue(key, out var existing))
                fields[key] = values;
            else
                foreach (string value in values)
                    if (!existing.Contains(value, StringComparer.Ordinal)) existing.Add(value);
        }
        return fields;
    }

    static string FirstField(Dictionary<string, List<string>> fields, params string[] keys)
    {
        foreach (string key in keys)
            if (fields.TryGetValue(key, out var values) && values.Count > 0)
                return values[0];
        return "";
    }

    static string AllFields(Dictionary<string, List<string>> fields, params string[] keys)
    {
        var parts = new List<string>();
        foreach (string key in keys)
            if (fields.TryGetValue(key, out var values))
                parts.AddRange(values);
        return string.Join(" ", parts);
    }

    public static string NormalizeRegion(string value)
    {
        string text = (value ?? "").Trim().ToUpperInvariant();
        if (text.Length == 0) return "";
        if (Regex.IsMatch(text, @"\bNTSC[- ]?U\b") || text.Contains("USA") || text.Contains("AMERICA"))
            return "NTSC-U";
        if (Regex.IsMatch(text, @"\bPAL\b") || Regex.IsMatch(text, @"\bEUR"))
            return "PAL";
        if (Regex.IsMatch(text, @"\bNTSC[- ]?J\b") || text.Contains("JAPAN")) return "NTSC-J";
        if (Regex.IsMatch(text, @"\bNTSC[- ]?K\b") || text.Contains("KOREA")) return "NTSC-K";
        if (Regex.IsMatch(text, @"\bNTSC[- ]?C\b") || text.Contains("CHINA")) return "NTSC-C";
        if (Regex.IsMatch(text, @"\bNTSC[- ]?T\b") || text.Contains("TAIWAN")) return "NTSC-T";
        return text.Length <= 24 ? text : "";
    }

    static string ExtractCoverUrl(string html, string platform)
    {
        Match match = Regex.Match(html,
            @"(?is)<img\b[^>]*\bsrc\s*=\s*[""']([^""']*(?:images2?/covers)/[^""']+)[""']");
        if (!match.Success) return "";
        string url = match.Groups[1].Value.Replace('\\', '/');
        if (url.Contains("none.jpg", StringComparison.OrdinalIgnoreCase)
            || url.Contains("/thumbs/", StringComparison.OrdinalIgnoreCase)) return "";
        int index;
        if (platform == "PS2"
            && (index = url.IndexOf("images2/covers/", StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            url = Origin + "/psx2/" + url[index..].TrimStart('/');
        }
        else if ((index = url.IndexOf("images/covers/", StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            url = Origin + "/" + url[index..].TrimStart('/');
        }
        else
        {
            return "";
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase))
            return "";
        if (uri.AbsolutePath.Contains("..", StringComparison.Ordinal)) return "";
        string ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" ? uri.AbsoluteUri : "";
    }

    public static GameMetadata ParsePage(string html, string pageUrl, string expectedPlatform,
        string expectedSerial, string expectedRegion = "")
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        string platform = pageUrl.Contains("/psx2/", StringComparison.OrdinalIgnoreCase)
            || pageUrl.Contains("games2/", StringComparison.OrdinalIgnoreCase) ? "PS2"
            : pageUrl.Contains("/games/", StringComparison.OrdinalIgnoreCase) ? "PS1" : "";
        if (platform.Length == 0 || platform != expectedPlatform) return null;
        var fields = ParseFields(html);
        string title = FirstField(fields, "OFFICIAL TITLE", "COMMON TITLE", "TITLE");
        if (title.Length == 0)
        {
            var header = Regex.Match(html,
                @"(?is)id\s*=\s*[""']table1[""'][^>]*>.*?<font\b[^>]*>(.*?)</font>");
            if (header.Success) title = CleanText(header.Groups[1].Value);
        }
        if (title.Length == 0)
        {
            var pageTitle = Regex.Match(html, @"(?is)<title>(.*?)</title>");
            if (pageTitle.Success)
                title = Regex.Replace(CleanText(pageTitle.Groups[1].Value),
                    @"\s*-\s*\((?:NTSC-[A-Z]|PAL)\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        }
        if (title.Length == 0) return null;

        string serialText = AllFields(fields, "SERIAL NUMBER(S)", "SERIAL NUMBERS",
            "SERIAL NUMBER IN DISC", "DISC NUMBER & PRINTED SERIAL NUMBER");
        var serials = SerialNormalizer.NormalizeAll(serialText);
        if (serials.Count == 0 && SerialNormalizer.IsCanonical(expectedSerial))
        {
            // Some pages use a different table layout; accept only if the exact
            // canonical serial is visibly present as a token on the page.
            if (SerialNormalizer.NormalizeAll(CleanText(html)).Contains(expectedSerial))
                serials.Add(expectedSerial);
            else
                return null;
        }
        if (SerialNormalizer.IsCanonical(expectedSerial) && !serials.Contains(expectedSerial))
            return null;
        string serial = SerialNormalizer.IsCanonical(expectedSerial) ? expectedSerial
            : serials.Count == 1 ? serials[0] : "";
        if (serial.Length == 0) return null;

        string regionText = FirstField(fields, "REGION", "REGION(S)");
        string region = NormalizeRegion(regionText);
        if (expectedRegion.Length > 0
            && !string.Equals(NormalizeRegion(expectedRegion), region, StringComparison.OrdinalIgnoreCase))
            return null;
        string mediaText = FirstField(fields, "MEDIA", "MEDIA TYPE", "DISC TYPE");
        string media = Regex.IsMatch(mediaText, @"(?i)\bDVD\b") ? "DVD"
            : Regex.IsMatch(mediaText, @"(?i)\bCD\b") ? "CD" : "";
        string date = FirstField(fields, "DATE RELEASED", "RELEASE DATE", "DATE");
        string year = "";
        var yearMatch = Regex.Match(date, @"\b(19[6-9]\d|20\d{2})\b");
        if (yearMatch.Success) year = yearMatch.Groups[1].Value;
        string languages = ExtractLanguages(html);
        string revision = FirstField(fields, "REVISION", "GAME VERSION", "VERSION");
        string discNumber = ExtractDiscNumber(html, serial);
        string genre = FirstField(fields, "GENRE / STYLE", "GENRE", "STYLE");
        string developer = FirstField(fields, "DEVELOPER", "DEVELOPER(S)");
        string publisher = FirstField(fields, "PUBLISHER", "PUBLISHER(S)");
        return new GameMetadata
        {
            Title = title,
            Serial = serial,
            OriginalSerial = serial,
            Platform = platform,
            Region = region,
            MediaType = media,
            ReleaseDate = date,
            Year = year,
            Languages = languages,
            Revision = revision,
            DiscNumber = discNumber,
            Developer = developer,
            Publisher = publisher,
            Genre = genre,
            CoverUrl = ExtractCoverUrl(html, platform),
            Provider = ProviderName,
            SourceUrl = pageUrl,
            Confidence = "serial"
        };
    }

    static string ExtractLanguages(string html)
    {
        int start = html.IndexOf("<!-- Languages Table -->", StringComparison.OrdinalIgnoreCase);
        int end = html.IndexOf("<!-- Game Description Table -->", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return "";
        string section = end > start ? html[start..end] : html[start..Math.Min(html.Length, start + 20000)];
        string text = CleanText(section);
        var found = new List<string>();
        foreach (string language in LanguageNames)
            if (Regex.IsMatch(text, @"\b" + Regex.Escape(language) + @"\b", RegexOptions.IgnoreCase)
                && !found.Contains(language, StringComparer.OrdinalIgnoreCase))
                found.Add(language);
        return string.Join(", ", found);
    }

    static string ExtractDiscNumber(string html, string serial)
    {
        var markers = Regex.Matches(html, @"(?i)\bDISC\s+(\d+)\b");
        if (markers.Count == 0) return "";
        for (int i = 0; i < markers.Count; i++)
        {
            int start = markers[i].Index;
            int end = i + 1 < markers.Count ? markers[i + 1].Index : Math.Min(html.Length, start + 1200);
            if (end <= start) continue;
            end = Math.Min(end, start + 1200);
            string slice = html[start..end];
            var serials = SerialNormalizer.NormalizeAll(CleanText(slice));
            if (serials.Contains(serial))
                return markers[i].Groups[1].Value;
        }
        return "";
    }

    public sealed record IndexEntry(string Serial, string Title, string Region, string Url);

    public static List<IndexEntry> ParseRegionIndex(string html, string indexUrl, string region)
    {
        var entries = new List<IndexEntry>();
        if (string.IsNullOrWhiteSpace(html)) return entries;
        var baseUri = new Uri(indexUrl);
        foreach (Match row in Regex.Matches(html, @"(?is)<tr\b[^>]*>(.*?)</tr>"))
        {
            string rowHtml = row.Groups[1].Value;
            if (!rowHtml.Contains("INFO", StringComparison.OrdinalIgnoreCase)) continue;
            var href = Regex.Match(rowHtml,
                @"(?is)<a\b[^>]*\bhref\s*=\s*[""']([^""']+\.html)[""']");
            if (!href.Success) continue;
            var cells = Regex.Matches(rowHtml, @"(?is)<td\b[^>]*>(.*?)</td>");
            if (cells.Count < 3) continue;
            string serial = "";
            foreach (Match serialMatch in Regex.Matches(CleanText(rowHtml), @"[A-Z]{4}-\d{5}",
                RegexOptions.IgnoreCase))
            {
                string candidate = SerialNormalizer.Normalize(serialMatch.Value);
                if (candidate.Length > 0) { serial = candidate; break; }
            }
            string title = CleanText(cells[2].Groups[1].Value);
            if (serial.Length == 0 || title.Length == 0) continue;
            if (!Uri.TryCreate(baseUri, href.Groups[1].Value, out var url)
                || url.Scheme != Uri.UriSchemeHttps
                || !string.Equals(url.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase))
                continue;
            entries.Add(new IndexEntry(serial, title, region, url.AbsoluteUri));
        }
        return entries;
    }
}
