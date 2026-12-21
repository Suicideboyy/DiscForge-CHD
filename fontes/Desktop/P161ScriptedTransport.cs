/// <summary>Deterministic in-process HTTP fixtures for the isolated P1.6.1 UI
/// test. Serves metadata/index/cover responses and never uses the network.</summary>
sealed class P161ScriptedTransport : IHttpTransport
{
    readonly object gate = new();
    public readonly List<string> Requests = new();
    public List<string> SnapshotRequests()
    {
        lock (gate) return new List<string>(Requests);
    }
    public int RequestCount;
    public int CancelledSlow;
    public volatile bool Offline;
    public string SlowUrlFragment = "";
    public int SlowDelayMs = 600;
    readonly Dictionary<string, SerialInfo> extra = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string serial, string title, string region = "NTSC-U", string media = "CD")
    {
        extra[serial.ToUpperInvariant()] = new SerialInfo(serial.ToUpperInvariant(), title, region,
            media, title + " Dev", title + " Pub", "2004");
    }

    bool TrySerial(string serial, out SerialInfo data) =>
        extra.TryGetValue(serial, out data) || SerialData.TryGetValue(serial, out data);

    public async Task<HttpFetchResult> GetAsync(string url, int maxBytes, TimeSpan timeout, string accept,
        CancellationToken cancellationToken, Func<Uri, bool> allowedHost = null)
    {
        lock (gate)
        {
            Requests.Add(url);
            RequestCount++;
        }
        if (Offline)
            throw new HttpFetchException(HttpFailureKind.Offline, "offline fixture");
        if (!string.IsNullOrEmpty(SlowUrlFragment)
            && url.Contains(SlowUrlFragment, StringComparison.OrdinalIgnoreCase))
        {
            try { await Task.Delay(SlowDelayMs, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref CancelledSlow);
                throw;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (url.Contains("/covers/", StringComparison.OrdinalIgnoreCase)
            || url.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            || url.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            return new HttpFetchResult(200, CoverBytes(), "image/jpeg", null, new Uri(url));
        }
        string lower = url.ToLowerInvariant();
        if (lower.Contains("games2/") || lower.Contains("/games/"))
        {
            var match = Regex.Match(url, @"([A-Z]{4}-[0-9]{5})\.html", RegexOptions.IgnoreCase);
            if (match.Success && TrySerial(match.Groups[1].Value.ToUpperInvariant(), out var data))
            {
                bool ps2 = lower.Contains("games2") || lower.Contains("/psx2/");
                string cover = ps2
                    ? "../images2/covers/T/" + data.Serial + ".jpg"
                    : "../images/covers/T/" + data.Serial + ".jpg";
                return Html(url, Page(data.Title, data.Serial, data.Region, data.Media, cover,
                    data.Developer, data.Publisher, data.Year));
            }
            return Html(url, "<html><body></body></html>", 404);
        }
        if (lower.Contains("ulist2.html") || lower.Contains("ulist.html"))
            return Html(url, Index(url, "ulist"));
        if (lower.Contains("plist2.html") || lower.Contains("plist.html"))
            return Html(url, Index(url, "plist"));
        if (lower.Contains("jlist2.html") || lower.Contains("jlist.html"))
            return Html(url, "<html><body><table></table></body></html>");
        return Html(url, "<html><body></body></html>", 404);
    }

    sealed record SerialInfo(string Serial, string Title, string Region, string Media,
        string Developer, string Publisher, string Year);

    static readonly Dictionary<string, SerialInfo> SerialData = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SLUS-00594"] = new("SLUS-00594", "Arc One Game", "NTSC-U", "CD", "Arc Dev", "Arc Pub", "1997"),
        ["SLUS-20001"] = new("SLUS-20001", "Arc Two Game", "PAL", "CD", "Two Dev", "Two Pub", "2001"),
        ["SLUS-20002"] = new("SLUS-20002", "Fallback Game", "NTSC-U", "CD", "Fallback Dev", "Fallback Pub", "2002"),
        ["SLUS-20003"] = new("SLUS-20003", "Arc Three", "NTSC-U", "CD", "Three Dev", "Three Pub", "2003"),
        ["SLUS-00002"] = new("SLUS-00002", "Internal Name Game", "NTSC-U", "CD", "Name Dev", "Name Pub", "1999"),
        ["SLUS-00003"] = new("SLUS-00003", "Cue Game", "NTSC-U", "CD", "Cue Dev", "Cue Pub", "1998"),
    };

    static string Index(string url, string kind)
    {
        bool ps2 = url.Contains("/psx2/", StringComparison.OrdinalIgnoreCase);
        var entries = new List<(string Serial, string Title, string Href)>();
        if (ps2 && kind == "ulist")
        {
            entries.Add(("SLUS-20002", "No Header Fallback", "games2/SLUS-20002.html"));
            entries.Add(("SLUS-20003", "Arc Three", "games2/SLUS-20003.html"));
        }
        if (!ps2 && kind == "ulist")
        {
            entries.Add(("SLUS-00594", "Arc One Game", "games/U/A/SLUS-00594.html"));
        }
        else if (!ps2 && kind == "plist")
        {
            entries.Add(("SLES-20001", "Arc Two Game", "games/E/A/SLES-20001.html"));
        }
        var builder = new StringBuilder("<html><body><table>");
        foreach (var entry in entries)
            builder.Append("<tr><td class=\"col1\"><a href=\"").Append(entry.Href)
                .Append("\">INFO</a></td><td>").Append(entry.Serial).Append("</td><td>&nbsp;")
                .Append(entry.Title).Append("</td><td>&nbsp;[E]</td></tr>");
        builder.Append("</table></body></html>");
        return builder.ToString();
    }

    static string Page(string title, string serial, string region, string media, string cover,
        string developer, string publisher, string year) =>
        "<html><head><title>" + title + " - (" + region + ")</title></head><body>"
        + "<table><tr><td>OFFICIAL TITLE</td><td>&nbsp;" + title + "</td></tr>"
        + "<tr><td>COMMON TITLE</td><td>&nbsp;" + title + "</td></tr>"
        + "<tr><td>SERIAL NUMBER(S)</td><td>&nbsp;" + serial + "</td></tr>"
        + "<tr><td>REGION</td><td>&nbsp;" + region + "</td></tr>"
        + "<tr><td>GENRE / STYLE</td><td>&nbsp;Action.</td></tr>"
        + "<tr><td>DEVELOPER</td><td>&nbsp;" + developer + ".</td></tr>"
        + "<tr><td>PUBLISHER</td><td>&nbsp;" + publisher + ".</td></tr>"
        + "<tr><td>DATE RELEASED</td><td>&nbsp;26 October " + year + "</td></tr>"
        + "<tr><td>MEDIA</td><td>&nbsp;" + media + "</td></tr></table>"
        + "<table><tr><td><img border=\"0\" src=\"" + cover + "\"></td></tr></table>"
        + "<!-- Languages Table --><table><tr><td>English</td><td>French</td></tr></table>"
        + "<!-- Game Description Table --><table><tr><td>DISC 1<br>" + serial + "</td></tr></table>"
        + "</body></html>";

    static HttpFetchResult Html(string url, string html, int status = 200) =>
        new(status, Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8", null, new Uri(url));

    static byte[] CoverBytes() => new byte[]
    {
        0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x02, 0x00, 0x02,
        0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x12, 0xFF, 0xD9
    };
}
