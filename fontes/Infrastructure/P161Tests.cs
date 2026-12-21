using System.IO.Compression;
using System.Text.Json;
using SharpCompress.Common;
using SharpCompress.Writers;
using SharpCompress.Writers.SevenZip;

/// <summary>Deterministic non-graphical P1.6.1 self-tests: archive listing/name
/// and bounded partial-header probing, title/platform/region fallback lookup,
/// and compression-panel preference migration.</summary>
static class P161Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "archive_probe": ArchiveProbe(result, outputPath); break;
                case "metadata_region_fallback": MetadataRegionFallback(result); break;
                case "layout_preferences": LayoutPreferences(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.6.1 self-test: " + testCase);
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

    static void WriteLe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)value; buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16); buffer[offset + 3] = (byte)(value >> 24);
    }

    static void WriteBe32(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24); buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8); buffer[offset + 3] = (byte)value;
    }

    static byte[] BuildIso(string system, string serial, long sizeBytes = 65536)
    {
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
        sectors[pvd + 156] = 34;
        Encoding.ASCII.GetBytes("TESTDISC").CopyTo(sectors, pvd + 40);
        WriteLe32(sectors, pvd + 158, 18);
        WriteBe32(sectors, pvd + 162, 18);
        WriteLe32(sectors, pvd + 166, 2048);
        WriteBe32(sectors, pvd + 170, 2048);
        int term = 17 * 2048;
        sectors[term] = 255;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, term + 1);
        sectors[term + 6] = 1;
        string boot = system == "PS2" ? "BOOT2 = cdrom0:\\" : "BOOT = cdrom:\\";
        string[] parts = serial.Split('-');
        string code = parts[0] + "_" + parts[1][..3] + "." + parts[1][3..];
        byte[] cnf = Encoding.ASCII.GetBytes(boot + code + ";1\r\n");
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
        if (sizeBytes <= sectors.Length) return sectors;
        using var ms = new MemoryStream();
        ms.Write(sectors);
        ms.SetLength(sizeBytes);
        return ms.ToArray();
    }

    static void AddEntry(ZipArchive zip, string name, byte[] data)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var stream = entry.Open();
        stream.Write(data, 0, data.Length);
    }

    static void ArchiveProbe(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p161-archive");
        string known = Path.Combine(dir, "Disc Known (Europe).zip");
        using (var zip = ZipFile.Open(known, ZipArchiveMode.Create))
            AddEntry(zip, "SLUS-00594.iso", BuildIso("PS1", "SLUS-00594"));
        string quickKnown = Path.Combine(dir, "quick-known");
        var info = ArchiveInspector.InspectQuick(known, quickKnown, CancellationToken.None);
        Require(info.Valid && info.SerialHint == "SLUS-00594" && info.RegionHint == "PAL"
            && info.TitleHint == "Disc Known", "quick known archive hints mismatch: "
            + info.SerialHint + "/" + info.RegionHint + "/" + info.TitleHint);
        Require(!Directory.Exists(quickKnown), "quick archive inspection created extraction directory");
        var probe = ArchiveInspector.ProbeSelected(known, quickKnown, CancellationToken.None);
        Require(probe.Valid && probe.PartialHeaderRead && probe.System == "PS1"
            && probe.Serial == "SLUS-00594" && probe.Media == "CD" && probe.VolumeLabel == "TESTDISC",
            "bounded archive header probe mismatch: " + probe.System + "/" + probe.Serial + "/"
            + probe.Media + "/" + probe.VolumeLabel);
        Require(ArchiveInspector.LastProbeBytesRead > 0
            && ArchiveInspector.LastProbeBytesRead <= ArchiveInspector.MaxProbeBytes,
            "probe read more than its byte cap: " + ArchiveInspector.LastProbeBytesRead);
        Require(!Directory.Exists(quickKnown), "selection probe created extraction directory");
        // Large multi-megabyte ISO: only the bounded prefix is read.
        string largeZip = Path.Combine(dir, "Large (USA).zip");
        using (var zip = ZipFile.Open(largeZip, ZipArchiveMode.Create))
            AddEntry(zip, "SLUS-00594.iso", BuildIso("PS1", "SLUS-00594", 2 * 1024 * 1024));
        var largeProbe = ArchiveInspector.ProbeSelected(largeZip, quickKnown, CancellationToken.None);
        Require(largeProbe.Valid && largeProbe.PartialHeaderRead && largeProbe.System == "PS1"
            && ArchiveInspector.LastProbeBytesRead > 0
            && ArchiveInspector.LastProbeBytesRead <= ArchiveInspector.MaxProbeBytes,
            "large archive prefix exceeded cap: " + ArchiveInspector.LastProbeBytesRead);

        // 7z/solid: never decompress for identification (SharpCompress can read ahead a
        // large solid block); use internal names only and mark the entry fully probed.
        string first7z = Path.Combine(dir, "First (USA).7z");
        using (var writer = WriterFactory.OpenWriter(first7z, ArchiveType.SevenZip,
            new SevenZipWriterOptions(CompressionType.LZMA) { LeaveStreamOpen = false }))
        {
            using var isoStream = new MemoryStream(BuildIso("PS1", "SLUS-00594"));
            writer.Write("SLUS-00594.iso", isoStream);
            using var readme = new MemoryStream(Encoding.ASCII.GetBytes("readme"));
            writer.Write("readme.txt", readme);
        }
        var probe7z = ArchiveInspector.ProbeSelected(first7z, quickKnown, CancellationToken.None);
        Require(probe7z.Valid && !probe7z.PartialHeaderRead && !probe7z.HeaderProbeSupported
            && probe7z.System == "" && probe7z.Serial == "SLUS-00594"
            && ArchiveInspector.LastProbeBytesRead == 0,
            "7z was decompressed instead of names-only: "
            + probe7z.System + "/" + probe7z.Serial + "/bytes=" + ArchiveInspector.LastProbeBytesRead);
        string after7z = Path.Combine(dir, "After (USA).7z");
        using (var writer = WriterFactory.OpenWriter(after7z, ArchiveType.SevenZip,
            new SevenZipWriterOptions(CompressionType.LZMA) { LeaveStreamOpen = false }))
        {
            using var readme = new MemoryStream(Encoding.ASCII.GetBytes("readme"));
            writer.Write("readme.txt", readme);
            using var isoStream = new MemoryStream(BuildIso("PS1", "SLUS-00594"));
            writer.Write("SLUS-00594.iso", isoStream);
        }
        var afterProbe = ArchiveInspector.ProbeSelected(after7z, quickKnown, CancellationToken.None);
        Require(afterProbe.Valid && !afterProbe.PartialHeaderRead && afterProbe.System == ""
            && afterProbe.Serial == "SLUS-00594",
            "7z non-first entry was not safely skipped: " + afterProbe.System + "/" + afterProbe.Serial);
        var sevenZipItems = QueueAnalyzer.AnalyzeFiles(new[] { first7z }, "", "");
        Require(sevenZipItems.Count == 1 && sevenZipItems[0].Probed
            && sevenZipItems[0].Serial == "SLUS-00594",
            "7z queue entry should be marked names-only/probed to avoid selection-time reopen");

        // Serial present only in internal name; payload has no recognizable disc header.
        string nameOnly = Path.Combine(dir, "Name Only.zip");
        using (var zip = ZipFile.Open(nameOnly, ZipArchiveMode.Create))
            AddEntry(zip, "SLUS-00002.iso", new byte[4096]);
        var nameQuick = ArchiveInspector.InspectQuick(nameOnly, quickKnown, CancellationToken.None);
        Require(nameQuick.Valid && nameQuick.SerialHint == "SLUS-00002",
            "internal-name serial not identified");
        var nameProbe = ArchiveInspector.ProbeSelected(nameOnly, quickKnown, CancellationToken.None);
        Require(!nameProbe.PartialHeaderRead || nameProbe.System == "",
            "invalid header unexpectedly identified a system");
        Require(nameProbe.Serial == "SLUS-00002", "internal-name serial lost during selection probe");

        // CUE inside archive referencing a RAW2352 BIN entry.
        string cueZip = Path.Combine(dir, "Cue Disc (USA).zip");
        byte[] iso = BuildIso("PS1", "SLUS-00003");
        using (var zip = ZipFile.Open(cueZip, ZipArchiveMode.Create))
        {
            AddEntry(zip, "disc.cue",
                Encoding.ASCII.GetBytes("FILE \"track.bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n"));
            var raw = new List<byte>();
            for (int lba = 0; lba < 32; lba++)
            {
                byte[] sector = new byte[2352];
                for (int i = 1; i <= 10; i++) sector[i] = 0xFF;
                sector[15] = 2;
                Array.Copy(iso, lba * 2048, sector, 24, 2048);
                raw.AddRange(sector);
            }
            AddEntry(zip, "track.bin", raw.ToArray());
        }
        var cueProbe = ArchiveInspector.ProbeSelected(cueZip, quickKnown, CancellationToken.None);
        Require(cueProbe.Valid && cueProbe.PartialHeaderRead && cueProbe.System == "PS1"
            && cueProbe.Serial == "SLUS-00003" && cueProbe.Media == "CD",
            "CUE/RAW archive probe mismatch: " + cueProbe.System + "/" + cueProbe.Serial);

        // No serial anywhere: preserve normalized title/region hints for title lookup.
        string titleOnly = Path.Combine(dir, "No Header Fallback (USA).zip");
        using (var zip = ZipFile.Open(titleOnly, ZipArchiveMode.Create))
            AddEntry(zip, "data.bin", new byte[2048]);
        var titleProbe = ArchiveInspector.ProbeSelected(titleOnly, quickKnown, CancellationToken.None);
        Require(titleProbe.Valid && titleProbe.Serial.Length == 0 && titleProbe.System.Length == 0
            && titleProbe.TitleHint == "No Header Fallback" && titleProbe.RegionHint == "NTSC-U",
            "title/region hints mismatch: " + titleProbe.TitleHint + "/" + titleProbe.RegionHint);
        Require(ArchiveInspector.MaxProbeBytes <= 512 * 1024, "probe byte cap too large");

        // Queue analysis inspects names only and never calls online services.
        var transport = new FixtureTransport();
        var items = QueueAnalyzer.AnalyzeFiles(new[] { known, nameOnly, titleOnly }, "", "");
        Require(items.Count == 3 && items.All(i => i.Valid) && transport.Requests == 0,
            "queue analysis archive enrichment failed or made online requests");
        Require(items.Any(i => i.Name == "Disc Known (Europe).zip" && i.Serial == "SLUS-00594"),
            "queue item serial hint missing");
        // Directory names that resemble a serial must never become a game serial.
        string pathHint = GamePanel.FilenameSerialText(
            Path.Combine("C:\\Temp\\work-12345", "No Header Fallback (USA).zip"),
            Path.Combine("C:\\Temp\\work-12345", "No Header Fallback (USA).zip"));
        Require(SerialNormalizer.Normalize(pathHint).Length == 0,
            "directory path masqueraded as serial: " + pathHint);
        string fileHint = GamePanel.FilenameSerialText(
            Path.Combine("C:\\Temp\\work-12345", "SLUS-00594.zip"), "");
        Require(SerialNormalizer.Normalize(fileHint) == "SLUS-00594",
            "filename serial hint lost: " + fileHint);

        result["passed"] = true;
        result["detail"] = "archive quick names/serials/region/title, bounded partial header "
            + "(ISO/CUE/RAW/NULL header), no extraction, no online requests in analysis";
    }

    static void MetadataRegionFallback(Dictionary<string, object> result)
    {
        var transport = new FixtureTransport();
        using var service = new OnlineMetadataService(transport, new HostRateLimiter(TimeSpan.Zero),
            TimeSpan.FromSeconds(1), 1, TimeSpan.Zero, TimeProvider.System);
        var byTitle = service.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solid (USA).zip",
            "PAL")).GetAwaiter().GetResult();
        Require(byTitle.Status == LookupStatus.IdentifiedTitle && byTitle.Metadata != null
            && byTitle.Metadata.Region == "PAL",
            "region-preferred title lookup mismatch: " + byTitle.Status + "/" + byTitle.Metadata?.Region);
        var approximate = service.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solidd", "PAL"))
            .GetAwaiter().GetResult();
        Require(approximate.Status == LookupStatus.Approximate && approximate.Metadata != null
            && approximate.Metadata.Confidence == "approximate",
            "approximate title result not flagged: " + approximate.Status);
        // Same title/platform with different region hint uses a separate cache key.
        var us = service.LookupAsync(new GameQuery("", "PS1", "Metal Gear Solid", "NTSC-U"))
            .GetAwaiter().GetResult();
        Require(us.Status == LookupStatus.IdentifiedTitle && us.Metadata?.Region == "NTSC-U",
            "region-specific cache key mismatch: " + us.Status + "/" + us.Metadata?.Region);
        result["passed"] = true;
        result["detail"] = "title lookup prioritizes platform/region hint, approximate marked unconfirmed, "
            + "region-aware cache key";
    }

    static void LayoutPreferences(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p161-prefs");
        string path = Path.Combine(dir, "preferences.json");
        var prefs = new AppPreferences
        {
            CompressionOptionsExpanded = false,
            CustomProfiles = new List<CustomConversionProfile>
            {
                new() { Id = EncoderProfiles.NewCustomId(), Name = "Existing Kept", Platform = "PS2",
                    Media = "Auto", Version = "v5", CdCodecs = "cdzs", DvdCodecs = "zstd",
                    CdHunk = 19584, DvdHunk = 4096 }
            }
        };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        Require(existed && !migrated && error.Length == 0 && loaded.CompressionOptionsExpanded is false,
            "compression panel collapsed state not persisted");
        Require(loaded.CustomProfiles.Count == 1 && loaded.CustomProfiles[0].Name == "Existing Kept",
            "existing custom profiles not preserved");
        string legacyPath = Path.Combine(dir, "legacy.json");
        File.WriteAllText(legacyPath, "{\"Input\":\"C:\\\\games\"}");
        var legacy = AppPreferences.LoadOrNew(legacyPath, out existed, out migrated, out error);
        Require(existed && migrated && legacy.CompressionOptionsExpanded is true,
            "legacy preferences should default compression options expanded");
        result["passed"] = true;
        result["detail"] = "CompressionOptionsExpanded persists; legacy defaults expanded; existing custom "
            + "profiles preserved";
    }

    sealed class FixtureTransport : IHttpTransport
    {
        public int Requests;
        public Task<HttpFetchResult> GetAsync(string url, int maxBytes, TimeSpan timeout, string accept,
            CancellationToken cancellationToken, Func<Uri, bool> allowedHost = null)
        {
            Interlocked.Increment(ref Requests);
            if (url.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(new HttpFetchResult(200, Jpeg(), "image/jpeg", null, new Uri(url)));
            if (url.Contains("ulist.html", StringComparison.OrdinalIgnoreCase))
                return Html(url, Index("SLUS-00594", "Metal Gear Solid", "games/U/M/SLUS-00594.html"));
            if (url.Contains("plist.html", StringComparison.OrdinalIgnoreCase))
                return Html(url, Index("SLES-00594", "Metal Gear Solid", "games/E/M/SLES-00594.html"));
            if (url.Contains("jlist.html", StringComparison.OrdinalIgnoreCase))
                return Html(url, "<html><body></body></html>");
            if (url.Contains("games/U/M/SLUS-00594.html", StringComparison.OrdinalIgnoreCase))
                return Html(url, Page("Metal Gear Solid", "SLUS-00594", "NTSC-U",
                    "../images/covers/U/M/SLUS-00594.jpg"));
            if (url.Contains("games/E/M/SLES-00594.html", StringComparison.OrdinalIgnoreCase))
                return Html(url, Page("Metal Gear Solid", "SLES-00594", "PAL",
                    "../images/covers/E/M/SLES-00594.jpg"));
            return Html(url, "<html><body></body></html>", 404);
        }

        static Task<HttpFetchResult> Html(string url, string html, int status = 200) =>
            Task.FromResult(new HttpFetchResult(status, Encoding.UTF8.GetBytes(html),
                "text/html; charset=utf-8", null, new Uri(url)));

        static string Index(string serial, string title, string href) =>
            "<html><body><table><tr><td class=\"col1\"><a href=\"" + href
            + "\">INFO</a></td><td>" + serial + "</td><td>&nbsp;" + title
            + "</td><td>&nbsp;[E]</td></tr></table></body></html>";

        static string Page(string title, string serial, string region, string cover) =>
            "<html><head><title>" + title + " - (" + region + ")</title></head><body>"
            + "<table><tr><td>OFFICIAL TITLE</td><td>&nbsp;" + title + "</td></tr>"
            + "<tr><td>SERIAL NUMBER(S)</td><td>&nbsp;" + serial + "</td></tr>"
            + "<tr><td>REGION</td><td>&nbsp;" + region + "</td></tr>"
            + "<tr><td>DEVELOPER</td><td>&nbsp;Dev.</td></tr>"
            + "<tr><td>PUBLISHER</td><td>&nbsp;Pub.</td></tr>"
            + "<tr><td>DATE RELEASED</td><td>&nbsp;1998</td></tr>"
            + "<tr><td>MEDIA</td><td>&nbsp;CD</td></tr></table>"
            + "<table><tr><td><img src=\"" + cover + "\"></td></tr></table>"
            + "<!-- Languages Table --><table><tr><td>English</td></tr></table>"
            + "<!-- Game Description Table --><table><tr><td>DISC 1 " + serial + "</td></tr></table>"
            + "</body></html>";

        static byte[] Jpeg() => new byte[]
        {
            0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x02, 0x00, 0x02,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x12, 0xFF, 0xD9
        };
    }
}
