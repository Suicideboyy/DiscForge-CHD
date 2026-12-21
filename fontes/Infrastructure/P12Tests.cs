using System.Text.Json;

/// <summary>Deterministic non-graphical P1.2 self-tests: serial normalization,
/// local identification, online metadata/covers, failures, limits, session cache,
/// cancellation and on-demand queue behavior. All network interactions use mock
/// transports; no external service is required for the suite.</summary>
static class P12Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    const long MiB = 1024L * 1024;

    sealed class ManualTime : TimeProvider
    {
        DateTimeOffset now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan value) => now += value;
    }

    sealed class FakeTransport : IHttpTransport
    {
        public readonly List<string> Requests = new();
        public Func<string, int, TimeSpan, string, CancellationToken, Task<HttpFetchResult>> Handler;

        public async Task<HttpFetchResult> GetAsync(string url, int maxBytes, TimeSpan timeout,
            string accept, CancellationToken cancellationToken, Func<Uri, bool> allowedHost = null)
        {
            lock (Requests) Requests.Add(url);
            var uri = new Uri(url);
            if (allowedHost != null && !allowedHost(uri))
                throw new HttpFetchException(HttpFailureKind.Blocked, "mock host blocked");
            if (Handler == null) throw new HttpFetchException(HttpFailureKind.Offline, "mock offline");
            return await Handler(url, maxBytes, timeout, accept, cancellationToken).ConfigureAwait(false);
        }
    }

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "serials": Serials(result); break;
                case "identification": Identification(result, outputPath); break;
                case "lookup_success": LookupSuccess(result, outputPath); break;
                case "title_search": TitleSearch(result, outputPath); break;
                case "failures": Failures(result); break;
                case "coalesce_cache": CoalesceCache(result, outputPath); break;
                case "covers": Covers(result, outputPath); break;
                case "lookup_session": LookupSessionTests(result); break;
                case "on_demand_queue": OnDemandQueue(result, outputPath); break;
                case "offline_boundary": OfflineBoundary(result); break;
                case "preferences_options": PreferencesOptions(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.2 self-test: " + testCase);
            }
            if (!(bool)result["passed"]) return 1;
            return 0;
        }
        catch (Exception ex)
        {
            result["passed"] = false;
            result["detail"] = ex.ToString();
            try { Write(outputPath, result); } catch (Exception) { }
            return 1;
        }
        finally
        {
            if ((bool)result["passed"])
            {
                try { Write(outputPath, result); } catch (Exception) { }
            }
        }
    }

    static void Write(string path, Dictionary<string, object> value)
    {
        string full = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, JsonSerializer.Serialize(value, Indented), new UTF8Encoding(false));
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static string WorkDir(string outputPath, string name)
    {
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Serials(Dictionary<string, object> result)
    {
        Require(SerialNormalizer.Normalize("SLUS_202.26") == "SLUS-20226", "underscore/dot failed");
        Require(SerialNormalizer.Normalize("SLUS-20226") == "SLUS-20226", "hyphen failed");
        Require(SerialNormalizer.Normalize("slus 20226") == "SLUS-20226", "space/case failed");
        Require(SerialNormalizer.Normalize("SLUS20226") == "SLUS-20226", "compact failed");
        foreach (string prefix in new[] { "SLUS", "SCUS", "SLES", "SCES", "SLPS", "SLPM", "SCPS", "SLKA", "TEST" })
        {
            string serial = prefix + "-12345";
            Require(SerialNormalizer.Normalize(prefix + "_123.45") == serial, "prefix failed: " + prefix);
            Require(SerialNormalizer.IsCanonical(serial), "canonical rejected: " + serial);
        }
        Require(SerialNormalizer.Normalize("not a serial") == "", "invalid text accepted");
        Require(SerialNormalizer.Normalize("SLUS-1234") == "", "short serial accepted");
        Require(SerialNormalizer.Normalize("SLUS-123456") == "", "long serial accepted");
        Require(SerialNormalizer.Normalize("SLUS-20226 SLES-50001") == "", "ambiguous multi-serial normalized");
        var all = SerialNormalizer.NormalizeAll("SLUS-20226 / SLES_500.01 / SLUS_202.26");
        Require(all.Count == 2 && all[0] == "SLUS-20226" && all[1] == "SLES-50001",
            "NormalizeAll mismatch: " + string.Join(",", all));
        Require(SerialNormalizer.Normalize("SLUS-20226 (Rev 1)") == "SLUS-20226",
            "serial with text failed");
        // Region/revision distinctions stay distinct.
        Require(SerialNormalizer.Normalize("SLES-50001") != SerialNormalizer.Normalize("SLUS-50001"),
            "regions collapsed");
        result["passed"] = true;
        result["detail"] = "variants, open 4-letter prefixes, canonical validation, multi-serial ambiguity "
            + "and region separation OK";
    }

    static void WriteIso(string path, string system, string serial, bool includeSerial = true,
        string volume = "TEST_VOLUME", bool bothBootLines = false)
    {
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
        byte[] vol = Encoding.ASCII.GetBytes(volume);
        Array.Copy(vol, 0, sectors, pvd + 40, Math.Min(32, vol.Length));
        sectors[pvd + 156] = 34;
        WriteLe32(sectors, pvd + 158, 18);
        WriteBe32(sectors, pvd + 162, 18);
        WriteLe32(sectors, pvd + 166, 2048);
        WriteBe32(sectors, pvd + 170, 2048);
        int term = 17 * 2048;
        sectors[term] = 255;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, term + 1);
        sectors[term + 6] = 1;
        string boot = system == "PS2" ? "BOOT2 = cdrom0:\\" : "BOOT = cdrom:\\";
        string code = "";
        if (includeSerial)
        {
            string[] parts = serial.Split('-');
            code = parts[0] + "_" + parts[1][..3] + "." + parts[1][3..];
        }
        byte[] cnf = Encoding.ASCII.GetBytes(bothBootLines
            ? "BOOT = cdrom:\\" + code + ";1\r\nBOOT2 = cdrom0:\\" + code + ";1\r\n"
            : boot + code + ";1\r\n");
        byte[] name = Encoding.ASCII.GetBytes("SYSTEM.CNF;1");
        int recLen = 33 + name.Length;
        if (recLen % 2 != 0) recLen++;
        int root = 18 * 2048;
        sectors[root] = (byte)recLen;
        WriteLe32(sectors, root + 2, 19);
        WriteBe32(sectors, root + 6, 19);
        WriteLe32(sectors, root + 10, cnf.Length);
        WriteBe32(sectors, root + 14, cnf.Length);
        sectors[root + 28] = 1;
        sectors[root + 32] = (byte)name.Length;
        Array.Copy(name, 0, sectors, root + 33, name.Length);
        Array.Copy(cnf, 0, sectors, 19 * 2048, cnf.Length);
        File.WriteAllBytes(path, sectors);
    }

    static void WriteLe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    static void WriteBe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    static void Identification(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-identify");
        string ps1Path = Path.Combine(dir, "SLUS-00001.iso");
        string ps2Path = Path.Combine(dir, "SLES-50001.iso");
        string missingPath = Path.Combine(dir, "missing.iso");
        string bothPath = Path.Combine(dir, "both.iso");
        WriteIso(ps1Path, "PS1", "SLUS-00001");
        WriteIso(ps2Path, "PS2", "SLES-50001");
        WriteIso(missingPath, "PS1", "SLUS-00002", includeSerial: false);
        WriteIso(bothPath, "PS1", "SLUS-00003", bothBootLines: true);
        var ps1 = SystemClassifier.DetectIdentity(ps1Path, null, dir);
        Require(ps1.System == "PS1" && ps1.Serial == "SLUS-00001" && ps1.Media == "CD"
            && ps1.OriginalSerial.Length > 0 && ps1.VolumeLabel == "TEST_VOLUME",
            "PS1 identity mismatch: " + JsonSerializer.Serialize(ps1));
        var ps2 = SystemClassifier.DetectIdentity(ps2Path, null, dir);
        Require(ps2.System == "PS2" && ps2.Serial == "SLES-50001" && ps2.Media == "CD",
            "PS2 identity mismatch: " + JsonSerializer.Serialize(ps2));
        var missing = SystemClassifier.DetectIdentity(missingPath, null, dir);
        Require(missing.System == "PS1" && missing.Serial == "",
            "missing serial should preserve platform with empty serial");
        var bothIdentity = SystemClassifier.DetectIdentity(bothPath, null, dir);
        Require(bothIdentity.System == "", "BOOT+BOOT2 ambiguous disc should not be classified");
        Require(QueueAnalyzer.DetectIsoMedia("PS1", 0, 1000) == "CD", "PS1 media rule failed");
        Require(QueueAnalyzer.DetectIsoMedia("PS2", 0, QueueAnalyzer.MaxCdBytes) == "CD",
            "PS2 CD capacity boundary failed");
        Require(QueueAnalyzer.DetectIsoMedia("PS2", 0, QueueAnalyzer.MaxCdBytes + 2048) == "DVD",
            "PS2 DVD capacity rule failed");
        Require(QueueAnalyzer.DetectIsoMedia("PS2", 2, 1000) == "CD", "raw MODE2 rule failed");
        // CUE+BIN path uses the same bounded reader.
        string bin = Path.Combine(dir, "track.bin");
        byte[] raw = new byte[32 * 2352];
        Array.Copy(Encoding.ASCII.GetBytes("CD001"), 0, raw, 16 * 2352 + 1, 5);
        raw[16 * 2352] = 1;
        // Exact valid synthetic raw ISO is exercised by the conversion suite; here
        // verify that a malformed CUE reference is rejected by the parser.
        File.WriteAllBytes(bin, raw);
        string cue = Path.Combine(dir, "game.cue");
        File.WriteAllText(cue, "FILE \"../outside.bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
        bool blocked = false;
        try { SystemClassifier.DetectIdentity(cue, File.ReadAllText(cue), dir); }
        catch (IOException) { blocked = true; }
        Require(blocked, "unsafe CUE reference was not rejected");
        // Audio first track with a later data track must report the first-track
        // reason rather than a generic system-detection error.
        string groupDir = Path.Combine(dir, "track-group");
        Directory.CreateDirectory(groupDir);
        File.WriteAllBytes(Path.Combine(groupDir, "Game (Track 01).bin"), new byte[2352]);
        byte[] rawData = new byte[2352];
        rawData[0] = 0; rawData[11] = 0; rawData[15] = 1;
        for (int i = 1; i <= 10; i++) rawData[i] = 255;
        File.WriteAllBytes(Path.Combine(groupDir, "Game (Track 02).bin"), rawData);
        var groupItems = QueueAnalyzer.AnalyzeFiles(
            new[] { Path.Combine(groupDir, "Game (Track 01).bin") }, "", "");
        Require(groupItems.Count == 1 && !groupItems[0].Valid
            && groupItems[0].DetailKey == "First track has no RAW data sector; original CUE required.",
            "audio-first track-group reason mismatch: " + groupItems[0].DetailKey);
        // Header present after sector 0 within the shared bounded probe window.
        byte[] late = new byte[2 * 2352];
        Array.Copy(rawData, 0, late, 2352, rawData.Length);
        string latePath = Path.Combine(groupDir, "Late (Track 01).bin");
        File.WriteAllBytes(latePath, late);
        File.WriteAllBytes(Path.Combine(groupDir, "Late (Track 02).bin"), rawData);
        Require(MediaFiles.ReadRawMode(latePath) == 1
            && MediaFiles.ReadRawMode(latePath, MediaFiles.RawProbeSectors) == 1,
            "bounded RAW probe window did not find delayed header");
        var lateItems = QueueAnalyzer.AnalyzeFiles(new[] { latePath }, "", "");
        Require(lateItems.Count == 1 && lateItems[0].DetailKey !=
            "First track has no RAW data sector; original CUE required.",
            "queue analysis rejected a delayed RAW header accepted by reconstruction");
        result["passed"] = true;
        result["detail"] = "PS1 BOOT, PS2 BOOT2, missing/ambiguous serial, CD/DVD capacity, raw mode, "
            + "CUE containment, audio-first and delayed-header track-group probes OK";
    }

    static void WriteJpeg(string path, int width, int height)
    {
        using var stream = File.Create(path);
        byte[] head =
        {
            0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08,
            (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x12, 0xFF, 0xD9
        };
        stream.Write(head, 0, head.Length);
    }

    static string MinimalPage(string title, string serial, string region, string media,
        string cover, string extraSerial = "")
    {
        string coverTag = cover.Length > 0
            ? "<table><tr><td><img border=\"0\" src=\"" + cover + "\"></td></tr></table>" : "";
        string serials = serial + (extraSerial.Length > 0 ? " & " + extraSerial : "");
        return "<html><head><title>" + title + " - (" + region + ")</title></head><body>"
            + "<table class=\"tablestyle\" id=\"table1\"><tr><td><font face=\"Tahoma\">"
            + title + "</font></td></tr></table>"
            + "<table>"
            + "<tr><td>OFFICIAL TITLE</td><td>&nbsp;" + title + "</td></tr>"
            + "<tr><td>COMMON TITLE</td><td>&nbsp;" + title + "</td></tr>"
            + "<tr><td>SERIAL NUMBER(S)</td><td>&nbsp;" + serials + "</td></tr>"
            + "<tr><td>REGION</td><td>&nbsp;" + region + "</td></tr>"
            + "<tr><td>GENRE / STYLE</td><td>&nbsp;Action.</td></tr>"
            + "<tr><td>DEVELOPER</td><td>&nbsp;Dev Studio.</td></tr>"
            + "<tr><td>PUBLISHER</td><td>&nbsp;Pub House.</td></tr>"
            + "<tr><td>DATE RELEASED</td><td>&nbsp;26 October 2000</td></tr>"
            + "<tr><td>MEDIA</td><td>&nbsp;" + media + "</td></tr>"
            + "</table>" + coverTag
            + "<!-- Languages Table --><table><tr><td class=\"darkcell\">English</td>"
            + "<td class=\"darkcell\">French</td></tr></table>"
            + "<!-- Game Description Table --><table><tr><td>DISC 1<br>" + serial + "</td></tr></table>"
            + "</body></html>";
    }

    static string IndexPage(params (string Serial, string Title, string Href)[] entries)
    {
        var builder = new StringBuilder("<html><body><table>");
        foreach (var entry in entries)
            builder.Append("<tr><td class=\"col1\"><a href=\"").Append(entry.Href)
                .Append("\">INFO</a></td><td>").Append(entry.Serial).Append("</td><td>&nbsp;")
                .Append(entry.Title).Append("</td><td>&nbsp;[E]</td></tr>");
        builder.Append("</table></body></html>");
        return builder.ToString();
    }

    static Task<HttpFetchResult> Html(string url, string html, int status = 200,
        TimeSpan? retryAfter = null)
    {
        return Task.FromResult(new HttpFetchResult(status, Encoding.UTF8.GetBytes(html),
            "text/html; charset=utf-8", retryAfter, new Uri(url)));
    }

    static OnlineMetadataService NewService(FakeTransport transport, TimeProvider time = null,
        TimeSpan? minInterval = null, int maxAttempts = 3, int maxEntries = 32,
        int cacheBytes = 512 * 1024, bool retryDelay = false)
    {
        return new OnlineMetadataService(transport,
            new HostRateLimiter(minInterval ?? TimeSpan.Zero, time ?? TimeProvider.System),
            TimeSpan.FromSeconds(1), maxAttempts,
            retryDelay ? TimeSpan.FromMilliseconds(5) : TimeSpan.Zero,
            time ?? TimeProvider.System, maxEntries, cacheBytes);
    }

    static void LookupSuccess(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-lookup");
        var transport = new FakeTransport();
        string page = MinimalPage("Tekken Tag Tournament", "SLUS-20001", "NTSC-U", "CD",
            "../images2/covers/SLUS-20001.jpg");
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, page);
        using var service = NewService(transport);
        var found = service.LookupAsync(new GameQuery("slus_200.01", "PS2", "SLUS-20001.iso"))
            .GetAwaiter().GetResult();
        Require(found.Status == LookupStatus.Identified, "PS2 serial lookup failed: " + found.Status);
        Require(found.Metadata != null && found.Metadata.Title == "Tekken Tag Tournament"
            && found.Metadata.Serial == "SLUS-20001" && found.Metadata.Platform == "PS2"
            && found.Metadata.Region == "NTSC-U" && found.Metadata.MediaType == "CD"
            && found.Metadata.Developer == "Dev Studio." && found.Metadata.Publisher == "Pub House."
            && found.Metadata.Year == "2000" && found.Metadata.Languages.Contains("English")
            && found.Metadata.Languages.Contains("French") && found.Metadata.DiscNumber == "1"
            && found.Metadata.Provider == "PSX Data Center"
            && found.Metadata.CoverUrl == "https://psxdatacenter.com/psx2/images2/covers/SLUS-20001.jpg",
            "metadata parse mismatch: " + JsonSerializer.Serialize(found.Metadata));
        Require(transport.Requests.Count == 1
            && transport.Requests[0] == "https://psxdatacenter.com/psx2/games2/SLUS-20001.html",
            "PS2 request URL/count mismatch: " + string.Join(",", transport.Requests));
        Require(transport.Requests.All(u => !u.Contains("PRIVATE") && !u.Contains(".iso")),
            "private path leaked in request");
        var cached = service.LookupAsync(new GameQuery("SLUS-20001", "PS2", "other.iso"))
            .GetAwaiter().GetResult();
        Require(cached.Status == LookupStatus.Identified && cached.FromCache
            && transport.Requests.Count == 1, "cache hit did not avoid a request");
        // PS1 serial page parse and platform mismatch validation.
        string ps1Page = MinimalPage("Metal Gear Solid", "SLUS-00594", "NTSC-U", "",
            "../images/covers/U/M/SLUS-00594.jpg");
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, ps1Page);
        var ps1 = service.LookupAsync(new GameQuery("SLUS-00594", "PS1", "metal gear.iso"))
            .GetAwaiter().GetResult();
        Require(ps1.Status == LookupStatus.Identified && ps1.Metadata != null
            && ps1.Metadata.Platform == "PS1" && ps1.Metadata.Title == "Metal Gear Solid"
            && ps1.Metadata.CoverUrl == "https://psxdatacenter.com/images/covers/U/M/SLUS-00594.jpg",
            "PS1 lookup/cover URL mismatch: " + JsonSerializer.Serialize(ps1.Metadata));
        Require(transport.Requests.Last() == "https://psxdatacenter.com/games/SLUS-00594.html",
            "PS1 request URL mismatch");
        // Platform mismatch: a PS2 page is never accepted as a PS1 page.
        Require(PsxDataCenterProvider.ParsePage(page,
            "https://psxdatacenter.com/psx2/games2/SLUS-20001.html", "PS1", "SLUS-20001") == null,
            "parser accepted platform mismatch");
        transport.Handler = (url, max, timeout, accept, ct) => Html(url,
            MinimalPage("Other Game", "SLUS-20002", "NTSC-U", "CD", ""));
        var mismatch = service.LookupAsync(new GameQuery("SLUS-29999", "PS2", ""))
            .GetAwaiter().GetResult();
        Require(mismatch.Status == LookupStatus.InvalidResponse, "wrong serial page accepted: "
            + mismatch.Status);
        // Multi-disc page records the matching disc number and preserves serials.
        string multi = MinimalPage("Metal Gear Solid", "SLUS-00594", "NTSC-U", "CD", "", "SLUS-00776");
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, multi);
        var second = service.LookupAsync(new GameQuery("SLUS-00776", "PS1", ""))
            .GetAwaiter().GetResult();
        Require(second.Status == LookupStatus.Identified, "second disc lookup failed: " + second.Status);
        Require(string.IsNullOrEmpty(Directory.GetFileSystemEntries(dir).FirstOrDefault()),
            "lookup wrote persistent files into the work directory");
        result["passed"] = true;
        result["detail"] = "PS2/PS1 serial lookup, platform/region validation, metadata, disc number, "
            + "provider attribution, cover URL, cache hit and no disk persistence OK";
    }

    static void TitleSearch(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-title");
        var transport = new FakeTransport();
        string ps1Page = MinimalPage("Metal Gear Solid", "SLUS-00594", "NTSC-U", "",
            "../images/covers/U/M/SLUS-00594.jpg");
        string ps2Page = MinimalPage("Tekken Tag Tournament", "SLUS-20001", "NTSC-U", "CD",
            "../images2/covers/SLUS-20001.jpg");
        string empty = "<html><body><table></table></body></html>";
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            if (url == "https://psxdatacenter.com/ulist.html")
                return Html(url, IndexPage(("SLUS-00594", "Metal Gear Solid", "games/U/M/SLUS-00594.html")));
            if (url == "https://psxdatacenter.com/plist.html"
                || url == "https://psxdatacenter.com/jlist.html")
                return Html(url, empty);
            if (url == "https://psxdatacenter.com/games/U/M/SLUS-00594.html")
                return Html(url, ps1Page);
            if (url == "https://psxdatacenter.com/psx2/ulist2.html")
                return Html(url, IndexPage(("SLUS-20001", "Tekken Tag Tournament", "games2/SLUS-20001.html")));
            if (url == "https://psxdatacenter.com/psx2/plist2.html"
                || url == "https://psxdatacenter.com/psx2/jlist2.html")
                return Html(url, empty);
            if (url == "https://psxdatacenter.com/psx2/games2/SLUS-20001.html")
                return Html(url, ps2Page);
            return Html(url, empty, 404);
        };
        using var service = NewService(transport);
        var byTitle = service.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solid (USA).zip"))
            .GetAwaiter().GetResult();
        Require(byTitle.Status == LookupStatus.IdentifiedTitle && byTitle.Metadata != null
            && byTitle.Metadata.Serial == "SLUS-00594" && byTitle.Metadata.Title == "Metal Gear Solid"
            && byTitle.Metadata.Confidence == "title",
            "title lookup mismatch: " + byTitle.Status + " " + byTitle.Detail
            + " " + JsonSerializer.Serialize(byTitle.Metadata));
        int afterTitle = transport.Requests.Count;
        // Ambiguous exact title: two candidates -> no arbitrary selection, no page fetch.
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            if (url == "https://psxdatacenter.com/ulist.html")
                return Html(url, IndexPage(
                    ("SLUS-00594", "Metal Gear Solid", "games/U/M/SLUS-00594.html"),
                    ("SLUS-00595", "Metal Gear Solid", "games/U/M/SLUS-00595.html")));
            return Html(url, empty);
        };
        using var ambiguousService = NewService(transport);
        var ambiguous = ambiguousService.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solid"))
            .GetAwaiter().GetResult();
        Require(ambiguous.Status == LookupStatus.Ambiguous && ambiguous.Candidates.Count == 2
            && ambiguous.Metadata == null, "ambiguous title resolution mismatch: " + ambiguous.Status);
        Require(transport.Requests.Count >= afterTitle && !transport.Requests.Any(u =>
            u.EndsWith("SLUS-00595.html", StringComparison.Ordinal)), "ambiguous candidate page fetched");
        // Approximate title: flagged as approximate, never as a confirmed identification.
        string nearPage = MinimalPage("Metal Gear Solid", "SLUS-00594", "NTSC-U", "",
            "../images/covers/U/M/SLUS-00594.jpg");
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            if (url == "https://psxdatacenter.com/ulist.html")
                return Html(url, IndexPage(("SLUS-00594", "Metal Gear Solid", "games/U/M/SLUS-00594.html")));
            if (url == "https://psxdatacenter.com/games/U/M/SLUS-00594.html")
                return Html(url, nearPage);
            return Html(url, empty);
        };
        using var nearService = NewService(transport);
        var near = nearService.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solidd"))
            .GetAwaiter().GetResult();
        Require(near.Status == LookupStatus.Approximate && near.Metadata != null
            && near.Metadata.Confidence == "approximate",
            "approximate result mismatch: " + near.Status + " " + near.Detail);
        // A title candidate must also match the selected region index.
        string wrongRegionPage = MinimalPage("Metal Gear Solid", "SLUS-00594", "PAL", "",
            "../images/covers/U/M/SLUS-00594.jpg");
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            if (url == "https://psxdatacenter.com/ulist.html")
                return Html(url, IndexPage(("SLUS-00594", "Metal Gear Solid", "games/U/M/SLUS-00594.html")));
            if (url == "https://psxdatacenter.com/games/U/M/SLUS-00594.html")
                return Html(url, wrongRegionPage);
            return Html(url, empty);
        };
        using var regionService = NewService(transport);
        var regionMismatch = regionService.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solid"))
            .GetAwaiter().GetResult();
        Require(regionMismatch.Status == LookupStatus.InvalidResponse,
            "title region mismatch accepted: " + regionMismatch.Status);
        // Serial 404 does not fall back to a title guess.
        transport.Requests.Clear();
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, "missing", 404);
        using var noFallback = NewService(transport);
        var serialMiss = noFallback.LookupAsync(new GameQuery("SLUS-99999", "PS2", "Tekken Tag Tournament"))
            .GetAwaiter().GetResult();
        Require(serialMiss.Status == LookupStatus.NotFound && transport.Requests.Count == 1,
            "serial 404 unexpectedly triggered title fallback");
        result["passed"] = true;
        result["detail"] = "exact title+platform confirmation, ambiguous result without arbitrary pick, "
            + "approximate flagged, and serial-404 no title guessing OK";
    }

    static void Failures(Dictionary<string, object> result)
    {
        var transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, "missing", 404);
        using (var service = NewService(transport))
        {
            var first = service.LookupAsync(new GameQuery("SLUS-12345", "PS2", "")).GetAwaiter().GetResult();
            Require(first.Status == LookupStatus.NotFound && transport.Requests.Count == 1,
                "404 should not retry");
            var second = service.LookupAsync(new GameQuery("SLUS-12345", "PS2", "")).GetAwaiter().GetResult();
            Require(second.Status == LookupStatus.NotFound && second.FromCache
                && transport.Requests.Count == 1, "negative cache did not avoid repeated 404");
        }
        // Offline: retries are limited and the failure is not cached as not-found.
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
            Task.FromException<HttpFetchResult>(new HttpFetchException(HttpFailureKind.Offline, "offline"));
        using (var service = NewService(transport, maxAttempts: 3))
        {
            var offline = service.LookupAsync(new GameQuery("SLUS-12346", "PS2", "")).GetAwaiter().GetResult();
            Require(offline.Status == LookupStatus.Offline && transport.Requests.Count == 3,
                "offline retry/status mismatch: " + offline.Status + " requests=" + transport.Requests.Count);
            var again = service.LookupAsync(new GameQuery("SLUS-12346", "PS2", "")).GetAwaiter().GetResult();
            Require(again.Status == LookupStatus.Offline && transport.Requests.Count == 6,
                "offline failure was cached");
            Require(service.CachedResults == 0, "offline failure entered cache");
        }
        // Timeout.
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
            Task.FromException<HttpFetchResult>(new HttpFetchException(HttpFailureKind.Timeout, "timeout"));
        using (var service = NewService(transport, maxAttempts: 2))
        {
            var timeout = service.LookupAsync(new GameQuery("SLUS-12347", "PS2", "")).GetAwaiter().GetResult();
            Require(timeout.Status == LookupStatus.Timeout && transport.Requests.Count == 2,
                "timeout handling mismatch");
        }
        // 5xx: limited retries then temporarily unavailable.
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, "server error", 503);
        using (var service = NewService(transport, maxAttempts: 3))
        {
            var unavailable = service.LookupAsync(new GameQuery("SLUS-12348", "PS2", "")).GetAwaiter().GetResult();
            Require(unavailable.Status == LookupStatus.Unavailable && transport.Requests.Count == 3,
                "5xx retry/status mismatch: " + unavailable.Status + " requests=" + transport.Requests.Count);
        }
        // 429 with Retry-After: rate-limit status, cooldown respected (no immediate retry).
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
            Html(url, "slow down", 429, TimeSpan.FromSeconds(5));
        using (var service = NewService(transport, maxAttempts: 3))
        {
            var limited = service.LookupAsync(new GameQuery("SLUS-12349", "PS2", "")).GetAwaiter().GetResult();
            Require(limited.Status == LookupStatus.RateLimited && limited.RetryAfter == TimeSpan.FromSeconds(5)
                && transport.Requests.Count == 1,
                "429 handling mismatch: " + limited.Status + " " + limited.RetryAfter);
            var duringCooldown = service.LookupAsync(new GameQuery("SLUS-12350", "PS2", ""))
                .GetAwaiter().GetResult();
            Require(duringCooldown.Status == LookupStatus.RateLimited && transport.Requests.Count == 1,
                "cooldown was ignored: requests=" + transport.Requests.Count);
        }
        // 503 with Retry-After blocks subsequent requests as temporarily unavailable.
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
            Html(url, "maintenance", 503, TimeSpan.FromSeconds(4));
        using (var service = NewService(transport, maxAttempts: 3))
        {
            var unavailable = service.LookupAsync(new GameQuery("SLUS-12351", "PS2", "")).GetAwaiter().GetResult();
            Require(unavailable.Status == LookupStatus.Unavailable && unavailable.RetryAfter == TimeSpan.FromSeconds(4)
                && transport.Requests.Count == 1, "503 Retry-After mismatch");
            var blocked = service.LookupAsync(new GameQuery("SLUS-12352", "PS2", "")).GetAwaiter().GetResult();
            Require(blocked.Status == LookupStatus.Unavailable && blocked.RetryAfter is { } wait && wait > TimeSpan.Zero
                && transport.Requests.Count == 1, "503 Retry-After cooldown semantics not preserved: "
                + blocked.Status + " requests=" + transport.Requests.Count);
        }
        // Host allowlist is validated per hop/target before requests; lookalikes,
        // credentials and non-HTTPS are rejected, and a mocked redirect to an
        // unexpected host is rejected by the service's final-URI defense check.
        Func<Uri, bool> providerHost = u => string.Equals(u.Host, "psxdatacenter.com",
            StringComparison.OrdinalIgnoreCase);
        HttpData.ValidateTarget(new Uri("https://psxdatacenter.com/psx2/games2/SLUS-20001.html"), providerHost);
        foreach (string blockedUrl in new[]
        {
            "https://evil.test/path", "https://psxdatacenter.com.evil.test/path",
            "http://psxdatacenter.com/path", "https://user:pass@psxdatacenter.com/path"
        })
        {
            bool rejected = false;
            try { HttpData.ValidateTarget(new Uri(blockedUrl), providerHost); }
            catch (IOException) { rejected = true; }
            Require(rejected, "target not blocked: " + blockedUrl);
        }
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) => Task.FromResult(new HttpFetchResult(
            200, Encoding.UTF8.GetBytes("<html></html>"), "text/html", null, new Uri("https://evil.test/redirected")));
        using (var service = NewService(transport))
        {
            var redirected = service.LookupAsync(new GameQuery("SLUS-12356", "PS2", "")).GetAwaiter().GetResult();
            Require(redirected.Status == LookupStatus.InvalidResponse,
                "unexpected final redirect host was accepted: " + redirected.Status);
        }
        // Rate limiter serializes same-host work, spaces starts and cancels waiters.
        var limiter = new HostRateLimiter(TimeSpan.FromMilliseconds(45));
        int active = 0, maxActive = 0;
        var watch = Stopwatch.StartNew();
        async Task<int> Limited(int value)
        {
            return await limiter.RunAsync("limiter.test", async ct =>
            {
                int now = Interlocked.Increment(ref active);
                try
                {
                    int seen;
                    while ((seen = maxActive) < now
                        && Interlocked.CompareExchange(ref maxActive, now, seen) != seen) { }
                    await Task.Delay(5, ct).ConfigureAwait(false);
                    return value;
                }
                finally { Interlocked.Decrement(ref active); }
            }, CancellationToken.None).ConfigureAwait(false);
        }
        var limitedPair = Task.WhenAll(Limited(1), Limited(2)).GetAwaiter().GetResult();
        watch.Stop();
        Require(limitedPair.Length == 2 && maxActive == 1 && watch.ElapsedMilliseconds >= 30,
            "rate limiter spacing/concurrency mismatch: elapsed=" + watch.ElapsedMilliseconds
            + " maxActive=" + maxActive);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstFlight = limiter.RunAsync("wait.test", async ct =>
        {
            started.TrySetResult(true);
            await release.Task.WaitAsync(ct).ConfigureAwait(false);
            return 1;
        }, CancellationToken.None);
        started.Task.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        using (var waitCts = new CancellationTokenSource())
        {
            var waiting = limiter.RunAsync("wait.test", _ => Task.FromResult(2), waitCts.Token);
            waitCts.CancelAfter(30);
            bool canceledWhileWaiting = false;
            try { waiting.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { canceledWhileWaiting = true; }
            release.TrySetResult(true);
            Require(firstFlight.GetAwaiter().GetResult() == 1, "first limiter flight failed");
            Require(canceledWhileWaiting, "waiting limiter caller was not cancelled");
        }
        // Invalid response (wrong content type and malformed page).
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) => Task.FromResult(new HttpFetchResult(
            200, Encoding.UTF8.GetBytes("<html>"), "text/css", null, new Uri(url)));
        using (var service = NewService(transport, maxAttempts: 2))
        {
            var invalid = service.LookupAsync(new GameQuery("SLUS-12353", "PS2", "")).GetAwaiter().GetResult();
            Require(invalid.Status == LookupStatus.InvalidResponse && transport.Requests.Count == 1,
                "content-type validation mismatch");
        }
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) => Html(url, "<html><body>nothing</body></html>");
        using (var service = NewService(transport, maxAttempts: 2))
        {
            var invalid = service.LookupAsync(new GameQuery("SLUS-12354", "PS2", "")).GetAwaiter().GetResult();
            Require(invalid.Status == LookupStatus.InvalidResponse, "malformed page accepted: " + invalid.Status);
        }
        // Cancellation propagates and cancels the underlying transport call.
        transport = new FakeTransport();
        bool transportCancelled = false;
        transport.Handler = async (url, max, timeout, accept, ct) =>
        {
            try { await Task.Delay(5000, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { transportCancelled = true; throw; }
            return await Html(url, "late");
        };
        using (var service = NewService(transport, maxAttempts: 2))
        {
            using var cts = new CancellationTokenSource();
            var pending = service.LookupAsync(new GameQuery("SLUS-12355", "PS2", ""), cts.Token);
            Thread.Sleep(40);
            cts.Cancel();
            bool cancelled = false;
            try { pending.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { cancelled = true; }
            Require(cancelled, "cancellation did not propagate to caller");
            Thread.Sleep(120);
            Require(transportCancelled, "underlying request was not cancelled");
        }
        result["passed"] = true;
        result["detail"] = "404 no-retry + negative cache, offline/timeout/5xx limited retries and no "
            + "failure caching, 429/503 Retry-After cooldown, invalid responses and cancellation OK";
    }

    static void CoalesceCache(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-cache");
        var transport = new FakeTransport();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        string page = MinimalPage("Cached Game", "SLUS-30001", "NTSC-U", "CD", "");
        transport.Handler = async (url, max, timeout, accept, ct) =>
        {
            await gate.Task.WaitAsync(ct).ConfigureAwait(false);
            return await Html(url, page);
        };
        using (var service = NewService(transport))
        {
            var calls = Enumerable.Range(0, 6).Select(_ =>
                service.LookupAsync(new GameQuery("SLUS-30001", "PS2", ""))).ToArray();
            Thread.Sleep(60);
            Require(transport.Requests.Count == 1, "simultaneous requests were not deduplicated: "
                + transport.Requests.Count);
            gate.SetResult(true);
            var results = Task.WhenAll(calls).GetAwaiter().GetResult();
            Require(results.All(r => r.Status == LookupStatus.Identified) && transport.Requests.Count == 1,
                "deduplicated results/request count mismatch");
            Require(service.CachedResults >= 1, "successful result not cached");
        }
        // Session cache TTL, negative TTL and LRU eviction with a manual clock.
        var time = new ManualTime();
        transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            string serial = Regex.Match(url, @"[A-Z]{4}-\d{5}").Value;
            if (serial == "SLUS-40001") return Html(url, page, 404);
            return Html(url, MinimalPage("Game " + serial, serial, "NTSC-U", "CD", ""));
        };
        using (var service = NewService(transport, time, maxEntries: 2, cacheBytes: 4096))
        {
            var first = service.LookupAsync(new GameQuery("SLUS-30001", "PS2", "")).GetAwaiter().GetResult();
            Require(first.Status == LookupStatus.Identified && transport.Requests.Count == 1,
                "cache seed failed");
            time.Advance(TimeSpan.FromSeconds(20));
            var hit = service.LookupAsync(new GameQuery("SLUS-30001", "PS2", "")).GetAwaiter().GetResult();
            Require(hit.FromCache && transport.Requests.Count == 1, "TTL cache missed before expiry");
            time.Advance(TimeSpan.FromMinutes(31));
            var expired = service.LookupAsync(new GameQuery("SLUS-30001", "PS2", "")).GetAwaiter().GetResult();
            Require(expired.Status == LookupStatus.Identified && !expired.FromCache
                && transport.Requests.Count == 2, "TTL expiration did not refetch");
            // Negative cache expires with negative TTL (2 minutes).
            time.Advance(TimeSpan.FromSeconds(1));
            var miss = service.LookupAsync(new GameQuery("SLUS-40001", "PS2", "")).GetAwaiter().GetResult();
            Require(miss.Status == LookupStatus.NotFound, "negative cache seed failed");
            int before = transport.Requests.Count;
            var missCached = service.LookupAsync(new GameQuery("SLUS-40001", "PS2", ""))
                .GetAwaiter().GetResult();
            Require(missCached.FromCache && transport.Requests.Count == before, "negative cache miss");
            time.Advance(TimeSpan.FromMinutes(3));
            var missExpired = service.LookupAsync(new GameQuery("SLUS-40001", "PS2", ""))
                .GetAwaiter().GetResult();
            Require(missExpired.Status == LookupStatus.NotFound && transport.Requests.Count == before + 1,
                "negative TTL did not expire");
            // LRU: fill entries 30002/30003 (capacity 2), touch 30002, then load 30004;
            // 30003 is least recently used and must be evicted.
            transport.Requests.Clear();
            service.LookupAsync(new GameQuery("SLUS-30002", "PS2", "")).GetAwaiter().GetResult();
            service.LookupAsync(new GameQuery("SLUS-30003", "PS2", "")).GetAwaiter().GetResult();
            service.LookupAsync(new GameQuery("SLUS-30002", "PS2", "")).GetAwaiter().GetResult();
            Require(transport.Requests.Count == 2, "LRU seed requests mismatch");
            time.Advance(TimeSpan.FromMinutes(1));
            var touch = service.LookupAsync(new GameQuery("SLUS-30002", "PS2", "")).GetAwaiter().GetResult();
            Require(touch.FromCache && transport.Requests.Count == 2, "recent entry was not kept");
            service.LookupAsync(new GameQuery("SLUS-30004", "PS2", "")).GetAwaiter().GetResult();
            int afterFill = transport.Requests.Count;
            var evicted = service.LookupAsync(new GameQuery("SLUS-30003", "PS2", "")).GetAwaiter().GetResult();
            Require(!evicted.FromCache && transport.Requests.Count == afterFill + 1,
                "least recently used entry was not evicted");
            var kept = service.LookupAsync(new GameQuery("SLUS-30004", "PS2", "")).GetAwaiter().GetResult();
            Require(kept.FromCache, "newest entry was not kept");
        }
        // Direct memory-limit eviction test.
        var lru = new SessionLruCache<string, byte[]>(10, 100, TimeSpan.FromMinutes(5), b => b.Length);
        lru.Set("a", new byte[60]);
        lru.Set("b", new byte[60]);
        Require(lru.Count == 1 && !lru.TryGet("a", out _) && lru.TryGet("b", out _),
            "byte-limit LRU eviction failed");
        Require(string.IsNullOrEmpty(Directory.GetFileSystemEntries(dir).FirstOrDefault()),
            "cache wrote files to disk");
        result["passed"] = true;
        result["detail"] = "simultaneous deduplication, TTL positive/negative cache, LRU count and byte "
            + "limits, failure non-persistence and session-only memory OK";
    }

    static uint PngCrc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }
        return ~crc;
    }

    static byte[] PngChunk(string type, byte[] payload)
    {
        using var stream = new MemoryStream();
        int len = payload.Length;
        stream.Write(new byte[] { (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len }, 0, 4);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes, 0, 4);
        stream.Write(payload, 0, payload.Length);
        byte[] crcInput = typeBytes.Concat(payload).ToArray();
        uint crc = PngCrc32(crcInput);
        stream.Write(new byte[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }, 0, 4);
        return stream.ToArray();
    }

    static byte[] ValidPngBytes(int width, int height)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        byte[] ihdr = new byte[13];
        ihdr[0] = (byte)(width >> 24); ihdr[1] = (byte)(width >> 16);
        ihdr[2] = (byte)(width >> 8); ihdr[3] = (byte)width;
        ihdr[4] = (byte)(height >> 24); ihdr[5] = (byte)(height >> 16);
        ihdr[6] = (byte)(height >> 8); ihdr[7] = (byte)height;
        ihdr[8] = 8; ihdr[9] = 2; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        byte[] chunk = PngChunk("IHDR", ihdr);
        stream.Write(chunk, 0, chunk.Length);
        chunk = PngChunk("IDAT", new byte[] { 1, 2, 3, 4 });
        stream.Write(chunk, 0, chunk.Length);
        chunk = PngChunk("IEND", Array.Empty<byte>());
        stream.Write(chunk, 0, chunk.Length);
        return stream.ToArray();
    }

    static byte[] BuildPng(int width, int height, byte bitDepth, byte colorType,
        bool includePlte, bool includeIdat = true)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        byte[] ihdr = new byte[13];
        ihdr[0] = (byte)(width >> 24); ihdr[1] = (byte)(width >> 16);
        ihdr[2] = (byte)(width >> 8); ihdr[3] = (byte)width;
        ihdr[4] = (byte)(height >> 24); ihdr[5] = (byte)(height >> 16);
        ihdr[6] = (byte)(height >> 8); ihdr[7] = (byte)height;
        ihdr[8] = bitDepth; ihdr[9] = colorType;
        byte[] chunk = PngChunk("IHDR", ihdr);
        stream.Write(chunk, 0, chunk.Length);
        if (includePlte)
        {
            chunk = PngChunk("PLTE", new byte[] { 0, 0, 0, 255, 255, 255 });
            stream.Write(chunk, 0, chunk.Length);
        }
        if (includeIdat)
        {
            chunk = PngChunk("IDAT", new byte[] { 1, 2, 3, 4 });
            stream.Write(chunk, 0, chunk.Length);
        }
        chunk = PngChunk("IEND", Array.Empty<byte>());
        stream.Write(chunk, 0, chunk.Length);
        return stream.ToArray();
    }

    static byte[] BuildJpegWithoutScan()
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08,
            0, 100, 0, 64, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xD9 }, 0, 22);
        return stream.ToArray();
    }

    static byte[] ValidJpegBytes(int width, int height)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08,
            (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x12,
            0xFF, 0xD9 }, 0, 34);
        return stream.ToArray();
    }

    static void Covers(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-covers");
        byte[] png = ValidPngBytes(400, 300);
        byte[] jpeg = ValidJpegBytes(500, 350);
        Require(CoverImageValidator.TryInspect(png, out int w, out int h, out _)
            && w == 400 && h == 300, "PNG validation failed");
        Require(CoverImageValidator.TryInspect(jpeg, out w, out h, out _)
            && w == 500 && h == 350, "JPEG validation failed");
        Require(!CoverImageValidator.TryInspect(Encoding.UTF8.GetBytes("<html>not image</html>"),
            out _, out _, out _), "HTML accepted as image");
        Require(!CoverImageValidator.TryInspect(ValidPngBytes(5000, 10), out _, out _, out _),
            "oversized PNG dimensions accepted");
        Require(!CoverImageValidator.TryInspect(ValidJpegBytes(10, 5000), out _, out _, out _),
            "oversized JPEG dimensions accepted");
        byte[] truncated = jpeg.Take(jpeg.Length - 4).ToArray();
        Require(!CoverImageValidator.TryInspect(truncated, out _, out _, out _),
            "truncated JPEG accepted");
        byte[] trailing = jpeg.Concat(Encoding.ASCII.GetBytes("TRAILING")).ToArray();
        Require(!CoverImageValidator.TryInspect(trailing, out _, out _, out _),
            "JPEG with trailing garbage accepted");
        byte[] spoofPng = Encoding.ASCII.GetBytes("89504E470D0A1A0A" + "IHDRIDATIEND")
            .Select((b, i) => i < 8
                ? new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }[i] : b).ToArray();
        Require(!CoverImageValidator.TryInspect(spoofPng, out _, out _, out _),
            "spoofed PNG token payload accepted");
        byte[] badCrcPng = (byte[])png.Clone();
        badCrcPng[^1] ^= 0xFF;
        Require(!CoverImageValidator.TryInspect(badCrcPng, out _, out _, out _),
            "PNG with corrupted CRC accepted");
        byte[] pngTrailing = png.Concat(new byte[] { 0 }).ToArray();
        Require(!CoverImageValidator.TryInspect(pngTrailing, out _, out _, out _),
            "PNG with trailing data accepted");
        byte[] badDepthPng = BuildPng(10, 10, 1, 2, false, false);
        Require(!CoverImageValidator.TryInspect(badDepthPng, out _, out _, out _),
            "illegal PNG color/depth combination accepted");
        byte[] missingPalettePng = BuildPng(10, 10, 8, 3, false, false);
        Require(!CoverImageValidator.TryInspect(missingPalettePng, out _, out _, out _),
            "indexed PNG without PLTE accepted");
        byte[] palettePng = BuildPng(10, 10, 8, 3, true, true);
        Require(CoverImageValidator.TryInspect(palettePng, out _, out _, out _),
            "valid indexed PNG rejected");
        byte[] jpegNoScan = BuildJpegWithoutScan();
        Require(!CoverImageValidator.TryInspect(jpegNoScan, out _, out _, out _),
            "JPEG without SOS/scan accepted");
        byte[] huge = new byte[CoverImageValidator.MaxBytes + 10];
        huge[0] = 0xFF; huge[1] = 0xD8; huge[2] = 0xFF;
        Require(!CoverImageValidator.TryInspect(huge, out _, out _, out _),
            "oversized cover bytes accepted");

        var transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
        {
            if (url.Contains("psxdatacenter", StringComparison.OrdinalIgnoreCase))
            {
                if (url.Contains("SLUS-20001", StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(new HttpFetchResult(200, png, "image/png", null, new Uri(url)));
                return Html(url, "not found", 404);
            }
            if (url.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new HttpFetchResult(200, jpeg, "image/jpeg", null, new Uri(url)));
            return Html(url, "not found", 404);
        };
        using (var covers = new CoverService(transport, new HostRateLimiter(TimeSpan.Zero),
            TimeSpan.FromSeconds(1), 2, TimeSpan.Zero))
        {
            string providerUrl = "https://psxdatacenter.com/psx2/images2/covers/SLUS-20001.jpg";
            var loaded = covers.LoadAsync("SLUS-20001", "PS2", providerUrl).GetAwaiter().GetResult();
            Require(loaded.Status == CoverStatus.Loaded && loaded.Provider == "PSX Data Center"
                && loaded.Bytes.Length == png.Length && loaded.Width == 400 && loaded.Height == 300,
                "provider cover load failed: " + loaded.Status + " " + loaded.Detail);
            Require(transport.Requests.Count == 1 && transport.Requests[0] == providerUrl,
                "provider cover request mismatch");
            var hit = covers.LoadAsync("SLUS-20001", "PS2", providerUrl).GetAwaiter().GetResult();
            Require(hit.Status == CoverStatus.Loaded && hit.FromCache && transport.Requests.Count == 1,
                "cover cache hit missed");
            // Provider 404 -> serial fallback xlenore.
            transport.Requests.Clear();
            var fallback = covers.LoadAsync("SLUS-20002", "PS2", providerUrl.Replace("20001", "20002"))
                .GetAwaiter().GetResult();
            Require(fallback.Status == CoverStatus.Loaded && fallback.Url.Contains("xlenore/ps2-covers")
                && transport.Requests.Count == 2, "cover fallback failed: " + fallback.Status);
            Require(transport.Requests[1] ==
                "https://raw.githubusercontent.com/xlenore/ps2-covers/main/covers/default/SLUS-20002.jpg",
                "PS2 fallback URL mismatch: " + transport.Requests[1]);
            // PS1 fallback URL.
            transport.Requests.Clear();
            var ps1Fallback = covers.LoadBySerialAsync("SCES-01234", "PS1").GetAwaiter().GetResult();
            Require(ps1Fallback.Status == CoverStatus.Loaded
                && transport.Requests.Single() ==
                "https://raw.githubusercontent.com/xlenore/psx-covers/main/covers/default/SCES-01234.jpg",
                "PS1 fallback URL mismatch");
            // Provider URL bound to another serial is ignored; only the serial
            // fallback for the requested game is requested.
            transport.Requests.Clear();
            transport.Handler = (url, max, timeout, accept, ct) =>
            {
                if (url.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(new HttpFetchResult(200, jpeg, "image/jpeg", null, new Uri(url)));
                return Task.FromResult(new HttpFetchResult(200, png, "image/png", null, new Uri(url)));
            };
            using (var boundCovers = new CoverService(transport, new HostRateLimiter(TimeSpan.Zero),
                TimeSpan.FromSeconds(1), 1, TimeSpan.Zero))
            {
                var mismatched = boundCovers.LoadAsync("SLUS-20005", "PS2",
                    "https://psxdatacenter.com/psx2/images2/covers/SLUS-20001.jpg").GetAwaiter().GetResult();
                Require(mismatched.Status == CoverStatus.Loaded
                    && transport.Requests.Count == 1
                    && transport.Requests[0] ==
                    "https://raw.githubusercontent.com/xlenore/ps2-covers/main/covers/default/SLUS-20005.jpg",
                    "mismatched provider cover URL was fetched or fallback failed: "
                    + string.Join(",", transport.Requests));
            }
            // Invalid image payload -> invalid, then fallback valid? Here make both invalid.
            transport.Requests.Clear();
            transport.Handler = (url, max, timeout, accept, ct) => Task.FromResult(
                new HttpFetchResult(200, Encoding.UTF8.GetBytes("<html>bad</html>"), "image/jpeg",
                    null, new Uri(url)));
            using var invalidCovers = new CoverService(transport, new HostRateLimiter(TimeSpan.Zero),
                TimeSpan.FromSeconds(1), 1, TimeSpan.Zero);
            var invalid = invalidCovers.LoadAsync("SLUS-20003", "PS2",
                "https://psxdatacenter.com/psx2/images2/covers/SLUS-20003.jpg").GetAwaiter().GetResult();
            Require(invalid.Status == CoverStatus.Invalid, "invalid image accepted: " + invalid.Status);
            // Primary provider timeout/429/503 still tries the independent serial
            // fallback host and succeeds when it returns a valid cover.
            foreach (string failure in new[] { "timeout", "429", "503" })
            {
                transport = new FakeTransport();
                string primaryUrl = "https://psxdatacenter.com/psx2/images2/covers/SLUS-20011.jpg";
                transport.Handler = (url, max, timeout, accept, ct) =>
                {
                    if (url == primaryUrl)
                    {
                        if (failure == "timeout")
                            return Task.FromException<HttpFetchResult>(
                                new HttpFetchException(HttpFailureKind.Timeout, "timeout"));
                        return Html(url, "failure", failure == "429" ? 429 : 503,
                            TimeSpan.FromSeconds(5));
                    }
                    if (url.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                        return Task.FromResult(new HttpFetchResult(200, jpeg, "image/jpeg", null, new Uri(url)));
                    return Html(url, "not found", 404);
                };
                using var fallbackService = new CoverService(transport,
                    new HostRateLimiter(TimeSpan.Zero), TimeSpan.FromSeconds(1), 1, TimeSpan.Zero);
                var fellBack = fallbackService.LoadAsync("SLUS-20011", "PS2", primaryUrl)
                    .GetAwaiter().GetResult();
                Require(fellBack.Status == CoverStatus.Loaded
                    && fellBack.Url.Contains("xlenore/ps2-covers", StringComparison.Ordinal)
                    && transport.Requests.Count == 2,
                    "primary " + failure + " did not fall back to xlenore: " + fellBack.Status
                    + " requests=" + string.Join(",", transport.Requests));
            }
            // A primary response redirected to another allowlisted host is still
            // rejected by the per-source host predicate; serial fallback is used.
            transport = new FakeTransport();
            string redirectedPrimary = "https://psxdatacenter.com/psx2/images2/covers/SLUS-20012.jpg";
            transport.Handler = (url, max, timeout, accept, ct) =>
            {
                if (url == redirectedPrimary)
                    return Task.FromResult(new HttpFetchResult(200, png, "image/png", null,
                        new Uri("https://raw.githubusercontent.com/other/path.jpg")));
                if (url.Contains("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                    return Task.FromResult(new HttpFetchResult(200, jpeg, "image/jpeg", null, new Uri(url)));
                return Html(url, "not found", 404);
            };
            using (var crossHost = new CoverService(transport, new HostRateLimiter(TimeSpan.Zero),
                TimeSpan.FromSeconds(1), 1, TimeSpan.Zero))
            {
                var cross = crossHost.LoadAsync("SLUS-20012", "PS2", redirectedPrimary)
                    .GetAwaiter().GetResult();
                Require(cross.Status == CoverStatus.Loaded
                    && cross.Url.Contains("xlenore/ps2-covers", StringComparison.Ordinal),
                    "cross-host primary redirect was accepted: " + cross.Status + " " + cross.Url);
            }
            // Offline failures are not cached; retry count is bounded.
            transport = new FakeTransport();
            transport.Handler = (url, max, timeout, accept, ct) =>
                Task.FromException<HttpFetchResult>(new HttpFetchException(HttpFailureKind.Offline, "offline"));
            using var offlineCovers = new CoverService(transport, new HostRateLimiter(TimeSpan.Zero),
                TimeSpan.FromSeconds(1), 1, TimeSpan.Zero);
            var offline = offlineCovers.LoadBySerialAsync("SLUS-20004", "PS2").GetAwaiter().GetResult();
            Require(offline.Status == CoverStatus.Offline && transport.Requests.Count == 1,
                "cover offline status/count mismatch");
            var offlineAgain = offlineCovers.LoadBySerialAsync("SLUS-20004", "PS2").GetAwaiter().GetResult();
            Require(offlineAgain.Status == CoverStatus.Offline && transport.Requests.Count == 2,
                "cover offline failure was cached");
            // Covers never create files in the test work dir.
            Require(string.IsNullOrEmpty(Directory.GetFileSystemEntries(dir).FirstOrDefault()),
                "cover service wrote files to disk");
        }
        // Serial absent/unsupported platform => no download attempt.
        var noneTransport = new FakeTransport();
        using (var none = new CoverService(noneTransport, new HostRateLimiter(TimeSpan.Zero),
            TimeSpan.FromSeconds(1), 1, TimeSpan.Zero))
        {
            var missing = none.LoadAsync("", "PS2", "").GetAwaiter().GetResult();
            Require(missing.Status == CoverStatus.NotFound && noneTransport.Requests.Count == 0,
                "cover lookup without serial attempted network");
        }
        result["passed"] = true;
        result["detail"] = "valid PNG/JPEG validation, dimension/byte/truncation limits, provider cover, "
            + "xlenore serial fallback PS1/PS2, invalid payloads, offline non-cache and no disk files OK";
    }

    static void LookupSessionTests(Dictionary<string, object> result)
    {
        using var session = new LookupSession();
        var slow = session.RunAsync(async ct =>
        {
            await Task.Delay(80, ct).ConfigureAwait(false);
            return "slow";
        }, TimeSpan.Zero);
        Thread.Sleep(10);
        var fast = session.RunAsync(async ct =>
        {
            await Task.Delay(20, ct).ConfigureAwait(false);
            return "fast";
        }, TimeSpan.Zero);
        var fastOutcome = fast.GetAwaiter().GetResult();
        Require(fastOutcome.Result == "fast" && session.IsCurrent(fastOutcome.Generation),
            "latest selection result not current");
        bool cancelled = false;
        try { slow.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        Require(cancelled, "obsolete lookup was not cancelled");
        Require(!session.IsCurrent(fastOutcome.Generation - 1), "old generation still current");
        // Debounced request is canceled before its action starts.
        bool actionStarted = false;
        var debounced = session.RunAsync(async ct =>
        {
            actionStarted = true;
            await Task.Yield();
            return "old";
        }, TimeSpan.FromMilliseconds(250));
        Thread.Sleep(20);
        var immediate = session.RunAsync(ct => Task.FromResult("new"), TimeSpan.Zero);
        var immediateOutcome = immediate.GetAwaiter().GetResult();
        Require(immediateOutcome.Result == "new" && !actionStarted,
            "debounced obsolete lookup was not cancelled before start");
        bool debouncedCancelled = false;
        try { debounced.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { debouncedCancelled = true; }
        Require(debouncedCancelled, "debounced request did not cancel");
        session.Cancel();
        Require(!session.IsCurrent(immediateOutcome.Generation), "Cancel did not invalidate generation");
        result["passed"] = true;
        result["detail"] = "latest selection wins, obsolete lookups cancel, debounce prevents stale "
            + "work and generation invalidation OK";
    }

    static void OnDemandQueue(Dictionary<string, object> result, string outputPath)
    {
        string root = WorkDir(outputPath, "p12-queues");
        var counts = new List<string>();
        var transport = new FakeTransport();
        transport.Handler = (url, max, timeout, accept, ct) =>
            Html(url, MinimalPage("Queue Game", "SLUS-00001", "NTSC-U", "CD", ""));
        foreach (int n in new[] { 100, 642, 1000, 5000 })
        {
            transport.Requests.Clear();
            using var service = NewService(transport);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            var files = new List<string>();
            for (int i = 0; i < n; i++)
            {
                string f = Path.Combine(root, "Game " + i.ToString("D4") + ".iso");
                File.WriteAllBytes(f, new byte[2048]);
                files.Add(f);
            }
            var items = QueueAnalyzer.AnalyzeFiles(files, "", "");
            Require(items.Count == n, "queue analysis failed for " + n);
            Require(transport.Requests.Count == 0,
                "queue analysis triggered online requests: " + transport.Requests.Count);
            // Simulate one selected entry only: one metadata lookup regardless of queue size.
            var lookup = service.LookupAsync(new GameQuery("SLUS-00001", "PS1",
                items[0].Name)).GetAwaiter().GetResult();
            Require(lookup.Status == LookupStatus.Identified, "selected lookup failed");
            Require(transport.Requests.Count == 1,
                "queue size " + n + " generated " + transport.Requests.Count + " requests");
            counts.Add(n + "->1");
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        result["passed"] = true;
        result["detail"] = "queues 100/642/1000/5000 analyzed with 0 requests; one selected game -> "
            + "1 request (" + string.Join(", ", counts) + ")";
    }

    static void OfflineBoundary(Dictionary<string, object> result)
    {
        var flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Require(typeof(ConversionSession).GetFields(flags).All(f =>
            f.FieldType != typeof(OnlineMetadataService) && f.FieldType != typeof(CoverService)),
            "conversion pipeline still owns an online service");
        Require(typeof(QueueAnalyzer).Assembly.GetType("GameDatabase") == null
            && typeof(QueueAnalyzer).Assembly.GetType("BackupGameCatalog") == null
            && typeof(QueueAnalyzer).Assembly.GetType("GameRecord") == null,
            "local game database/catalog types still exist in the application");
        Require(typeof(Engine).GetFields(flags).All(f =>
            f.FieldType != typeof(OnlineMetadataService) && f.FieldType != typeof(CoverService)),
            "conversion engine depends on online services");
        Require(typeof(MediaFiles).GetMethods(flags).Any(m => m.Name == "NormalizeSerial")
            && SerialNormalizer.Normalize("SLUS_202.26") == "SLUS-20226",
            "central serial normalization missing");
        result["passed"] = true;
        result["detail"] = "conversion pipeline has no online service/database dependency; local "
            + "identification and serial normalization remain independent of connectivity";
    }

    static void PreferencesOptions(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p12-prefs");
        string path = Path.Combine(dir, "preferences.json");
        var prefs = new AppPreferences
        {
            Input = Path.Combine(dir, "games"), Output = Path.Combine(dir, "out"),
            AutoIdentify = false, Online = false, LoadCovers = false
        };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        Require(existed && !migrated && error.Length == 0 && !loaded.AutoIdentify && !loaded.Online
            && !loaded.LoadCovers, "online option persistence round trip failed");
        string legacyPath = Path.Combine(dir, "legacy.json");
        File.WriteAllText(legacyPath, "{\"Input\":\"" + prefs.Input.Replace("\\", "\\\\")
            + "\",\"Language\":\"en\",\"Online\":false,\"DeleteOriginal\":false}");
        var legacy = AppPreferences.LoadOrNew(legacyPath, out existed, out migrated, out error);
        Require(existed && migrated && !legacy.Online && legacy.AutoIdentify && legacy.LoadCovers
            && legacy.SchemaVersion == 2, "legacy online option defaults failed");
        result["passed"] = true;
        result["detail"] = "automatic lookup, online query and covers options persist atomically; "
            + "legacy preferences default safely to enabled online options unless Online was false";
    }
}
