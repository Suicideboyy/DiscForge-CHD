using System.IO.Compression;
using System.Text.Json;

/// <summary>Deterministic non-graphical P1.3/P1.4 tests: cancellation during
/// extraction/prefetch/encoding/verification/finalization, early metadata while
/// decompressing, preference/restore persistence, changelog structure, settings
/// localization and profile compatibility notes.</summary>
static class P13Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    const int MiB = 1024 * 1024;

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "early_metadata": EarlyMetadata(result, outputPath); break;
                case "cancel_extraction": CancelExtraction(result, outputPath); break;
                case "cancel_prefetch": CancelPrefetch(result, outputPath); break;
                case "cancel_encoding": CancelEncoding(result, outputPath); break;
                case "cancel_verify": CancelVerify(result, outputPath); break;
                case "cancel_post_verify": CancelPostVerify(result, outputPath); break;
                case "preferences_restore": PreferencesRestore(result, outputPath); break;
                case "changelog": Changelog(result); break;
                case "settings_translations": SettingsTranslations(result); break;
                case "profile_notes": ProfileNotes(result); break;
                case "queue_cancel": QueueCancel(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.3/P1.4 self-test: " + testCase);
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
            ArchiveReader.TestChunkDelayMs = 0;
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

    static void CreateIso(string path, string system, string serial, long sizeBytes, bool patterned = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
        byte[] vol = Encoding.ASCII.GetBytes("TEST_VOLUME");
        Array.Copy(vol, 0, sectors, pvd + 40, vol.Length);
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
        using var stream = File.Create(path);
        stream.Write(sectors, 0, sectors.Length);
        if (sizeBytes > sectors.Length)
        {
            if (!patterned)
            {
                stream.SetLength(sizeBytes);
            }
            else
            {
                byte[] buffer = new byte[131072];
                uint state = 0x12345678;
                long remaining = sizeBytes - sectors.Length;
                while (remaining > 0)
                {
                    for (int i = 0; i < buffer.Length; i++)
                    {
                        state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                        buffer[i] = (byte)state;
                    }
                    int count = (int)Math.Min(buffer.Length, remaining);
                    stream.Write(buffer, 0, count);
                    remaining -= count;
                }
            }
        }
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

    static void CreateRawBin(string isoPath, string binPath)
    {
        using var input = File.OpenRead(isoPath);
        using var output = File.Create(binPath);
        byte[] source = new byte[2048];
        byte[] sector = new byte[2352];
        while (input.Read(source, 0, source.Length) == source.Length)
        {
            Array.Clear(sector);
            sector[0] = 0;
            for (int i = 1; i <= 10; i++) sector[i] = 0xFF;
            sector[11] = 0;
            sector[15] = 2;
            Array.Copy(source, 0, sector, 24, source.Length);
            output.Write(sector, 0, sector.Length);
        }
    }

    static string CreateZip(string archivePath, string isoPath, string entryName)
    {
        using var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create);
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var output = entry.Open();
        using var input = File.OpenRead(isoPath);
        input.CopyTo(output);
        return archivePath;
    }

    static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    static List<string> Leftovers(string input)
    {
        string temp = Path.Combine(input, "temp");
        if (!Directory.Exists(temp)) return new List<string>();
        return Directory.GetDirectories(temp).Where(d =>
            Path.GetFileName(d).StartsWith("native-", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    static EncoderSettings ProfileSettings(string input, string output, EncoderProfileKind kind)
    {
        var settings = new EncoderSettings
        {
            Input = input, Output = output, Online = false, Delete = false,
            ChdmanPath = "", ThreadsAuto = true, Threads = Math.Max(1, Environment.ProcessorCount)
        };
        EncoderProfiles.ApplyPreset(settings, kind);
        return settings;
    }

    static bool HasCancellationLog(List<string> lines) =>
        lines.Any(l => l.Contains("Cancelando", StringComparison.OrdinalIgnoreCase)
            || l.Contains("Conversion cancelled", StringComparison.OrdinalIgnoreCase));

    static void EarlyMetadata(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-early");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso = Path.Combine(dir, "SLUS-20001.iso");
        CreateIso(iso, "PS2", "SLUS-20001", 16 * MiB);
        string archive = CreateZip(Path.Combine(input, "SLUS-20001.zip"), iso, "SLUS-20001.iso");
        string before = Sha256(archive);
        var lines = new List<string> { };
        var watch = Stopwatch.StartNew();
        long extractStart = -1, earlyTime = -1, conversionStart = -1;
        int extractionLines = 0;
        ArchiveReader.TestChunkDelayMs = 8;
        try
        {
            var settings = ProfileSettings(input, output, EncoderProfileKind.Ps2Performance);
            int code = Engine.Run(settings, line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                    if (line.StartsWith("Descompactando", StringComparison.OrdinalIgnoreCase))
                    {
                        extractionLines++;
                        if (extractStart < 0) extractStart = watch.ElapsedMilliseconds;
                    }
                    if (line.StartsWith("Compressing", StringComparison.OrdinalIgnoreCase)
                        && conversionStart < 0) conversionStart = watch.ElapsedMilliseconds;
                    if (line.StartsWith("GUI_GAME:", StringComparison.Ordinal) && earlyTime < 0)
                    {
                        try
                        {
                            var info = JsonData.Read<GameInfo>(Encoding.UTF8.GetString(
                                Convert.FromBase64String(line[9..])));
                            if (info.Serial == "SLUS-20001" && info.System == "PS2"
                                && info.Status == "EXTRACTING")
                                earlyTime = watch.ElapsedMilliseconds;
                        }
                        catch (Exception) { }
                    }
                }
            }).GetAwaiter().GetResult();
            Require(code == 0, "early metadata conversion failed rc=" + code);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        Require(extractionLines == 1, "archive extracted more than once: " + extractionLines);
        Require(extractStart >= 0 && earlyTime >= 0 && conversionStart >= 0,
            "missing timestamps: extract=" + extractStart + " early=" + earlyTime
            + " convert=" + conversionStart);
        Require(earlyTime >= extractStart && earlyTime < conversionStart,
            "early identification not emitted during extraction: extract=" + extractStart
            + " early=" + earlyTime + " convert=" + conversionStart);
        Require(lines.Any(l => l.StartsWith("Early identification: SLUS-20001 (PS2)",
            StringComparison.Ordinal)), "early identification log line missing");
        Require(Sha256(archive) == before, "archive changed during early metadata test");
        Require(Leftovers(input).Count == 0, "temporary work directories left after early metadata test");

        // RAW2352 .bin entries must also expose early metadata while still extracting.
        string rawInput = Path.Combine(dir, "raw-input"), rawOutput = Path.Combine(dir, "raw-output");
        Directory.CreateDirectory(rawInput); Directory.CreateDirectory(rawOutput);
        string rawBin = Path.Combine(dir, "SLUS-20001.bin");
        CreateRawBin(iso, rawBin);
        string rawArchive = CreateZip(Path.Combine(rawInput, "SLUS-20001-bin.zip"), rawBin, "SLUS-20001.bin");
        string rawBefore = Sha256(rawArchive);
        var rawLines = new List<string>();
        var rawWatch = Stopwatch.StartNew();
        long rawExtract = -1, rawEarly = -1, rawConvert = -1;
        int rawExtractions = 0;
        ArchiveReader.TestChunkDelayMs = 8;
        try
        {
            var rawSettings = ProfileSettings(rawInput, rawOutput, EncoderProfileKind.Ps2Performance);
            int rawCode = Engine.Run(rawSettings, line =>
            {
                lock (rawLines)
                {
                    rawLines.Add(line);
                    if (line.StartsWith("Descompactando", StringComparison.OrdinalIgnoreCase))
                    {
                        rawExtractions++;
                        if (rawExtract < 0) rawExtract = rawWatch.ElapsedMilliseconds;
                    }
                    if (line.StartsWith("Compressing", StringComparison.OrdinalIgnoreCase)
                        && rawConvert < 0) rawConvert = rawWatch.ElapsedMilliseconds;
                    if (line.StartsWith("GUI_GAME:", StringComparison.Ordinal) && rawEarly < 0)
                    {
                        try
                        {
                            var info = JsonData.Read<GameInfo>(Encoding.UTF8.GetString(
                                Convert.FromBase64String(line[9..])));
                            if (info.Serial == "SLUS-20001" && info.System == "PS2"
                                && info.Status == "EXTRACTING")
                                rawEarly = rawWatch.ElapsedMilliseconds;
                        }
                        catch (Exception) { }
                    }
                }
            }).GetAwaiter().GetResult();
            Require(rawCode == 0, "raw bin early metadata conversion failed rc=" + rawCode);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        Require(rawExtractions == 1, "raw bin archive extracted more than once: " + rawExtractions);
        Require(rawExtract >= 0 && rawEarly >= rawExtract && rawConvert > rawEarly,
            "raw bin early identification not during extraction: extract=" + rawExtract
            + " early=" + rawEarly + " convert=" + rawConvert);
        Require(Sha256(rawArchive) == rawBefore, "raw bin archive changed during early metadata test");
        Require(Leftovers(rawInput).Count == 0, "temporary work directories left after raw bin early test");

        // Prefetched second archive: the background partial-disc probe must make
        // early metadata available before the second conversion starts.
        string pfInput = Path.Combine(dir, "prefetch-input"), pfOutput = Path.Combine(dir, "prefetch-output");
        Directory.CreateDirectory(pfInput); Directory.CreateDirectory(pfOutput);
        string pfIso1 = Path.Combine(dir, "SLUS-20001-pf.iso"), pfIso2 = Path.Combine(dir, "SLUS-20002-pf.iso");
        CreateIso(pfIso1, "PS2", "SLUS-20001", 16 * MiB);
        CreateIso(pfIso2, "PS2", "SLUS-20002", 16 * MiB);
        string pfArchive1 = CreateZip(Path.Combine(pfInput, "SLUS-20001.zip"), pfIso1, "SLUS-20001.iso");
        string pfArchive2 = CreateZip(Path.Combine(pfInput, "SLUS-20002.zip"), pfIso2, "SLUS-20002.iso");
        string pfBefore1 = Sha256(pfArchive1), pfBefore2 = Sha256(pfArchive2);
        var pfLines = new List<string>();
        bool secondEntry = false, secondEarly = false, secondEncoding = false, secondEarlyBeforeEncoding = false;
        ArchiveReader.TestChunkDelayMs = 4;
        try
        {
            var pfSettings = ProfileSettings(pfInput, pfOutput, EncoderProfileKind.Ps2Performance);
            int pfCode = Engine.Run(pfSettings, line =>
            {
                lock (pfLines)
                {
                    pfLines.Add(line);
                    if (line.StartsWith("Entrada 2 /", StringComparison.Ordinal)) secondEntry = true;
                    if (line.StartsWith("Compressing", StringComparison.OrdinalIgnoreCase)
                        || line.StartsWith("Comprimindo", StringComparison.OrdinalIgnoreCase))
                    {
                        if (secondEntry) secondEncoding = true;
                    }
                    if (line.StartsWith("GUI_GAME:", StringComparison.Ordinal))
                    {
                        try
                        {
                            var info = JsonData.Read<GameInfo>(Encoding.UTF8.GetString(
                                Convert.FromBase64String(line[9..])));
                            if (secondEntry && info.Serial == "SLUS-20002" && info.System == "PS2"
                                && info.Status == "EXTRACTING")
                            {
                                secondEarly = true;
                                if (!secondEncoding) secondEarlyBeforeEncoding = true;
                            }
                        }
                        catch (Exception) { }
                    }
                }
            }).GetAwaiter().GetResult();
            Require(pfCode == 0, "prefetch early metadata conversion failed rc=" + pfCode);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        Require(secondEntry && secondEarly && secondEarlyBeforeEncoding,
            "prefetched second archive early metadata missing/ordered wrong: entry=" + secondEntry
            + " early=" + secondEarly + " beforeEncoding=" + secondEarlyBeforeEncoding);
        Require(Sha256(pfArchive1) == pfBefore1 && Sha256(pfArchive2) == pfBefore2,
            "prefetch archives changed during early metadata test");
        Require(Leftovers(pfInput).Count == 0, "temporary work directories left after prefetch early test");
        result["metrics"] = new Dictionary<string, object>
        {
            ["extractionStartMs"] = extractStart, ["earlyMetadataMs"] = earlyTime,
            ["conversionStartMs"] = conversionStart,
            ["earlyLeadMs"] = conversionStart - earlyTime
        };
        result["passed"] = true;
        result["detail"] = "early GUI_GAME serial/platform at " + earlyTime + " ms during extraction "
            + "(extract start " + extractStart + " ms, conversion start " + conversionStart
            + " ms); single extraction; source unchanged";
    }

    static void CancelExtraction(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-cancel-extract");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso = Path.Combine(dir, "SLUS-00001.iso");
        CreateIso(iso, "PS1", "SLUS-00001", 16 * MiB);
        string archive = CreateZip(Path.Combine(input, "SLUS-00001.zip"), iso, "SLUS-00001.iso");
        string before = Sha256(archive);
        var lines = new List<string>();
        var watch = Stopwatch.StartNew();
        long cancelCallMs = -1, cancelReturnedMs = -1;
        bool extraction = false, canceled = false;
        ArchiveReader.TestChunkDelayMs = 10;
        try
        {
            var settings = ProfileSettings(input, output, EncoderProfileKind.Ps1Performance);
            int code = Engine.Run(settings, line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                    if (line.StartsWith("Descompactando", StringComparison.OrdinalIgnoreCase))
                        extraction = true;
                    if (extraction && !canceled && line.StartsWith("Etapa:", StringComparison.Ordinal))
                    {
                        canceled = true;
                        long start = watch.ElapsedMilliseconds;
                        Engine.CancelNow();
                        cancelCallMs = watch.ElapsedMilliseconds - start;
                        cancelReturnedMs = watch.ElapsedMilliseconds;
                    }
                }
            }).GetAwaiter().GetResult();
            Require(code == 2, "extraction cancellation rc=" + code);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        long total = watch.ElapsedMilliseconds;
        Require(canceled && cancelCallMs >= 0 && cancelCallMs < 250,
            "cancel call blocked caller for " + cancelCallMs + " ms");
        Require(total - cancelReturnedMs < 8000, "extraction cancellation took too long: "
            + (total - cancelReturnedMs) + " ms");
        Require(Sha256(archive) == before, "source archive changed on extraction cancel");
        Require(Directory.GetFiles(output, "*.chd").Length == 0, "output created on extraction cancel");
        Require(Leftovers(input).Count == 0, "temporary work directories left after extraction cancel");
        Require(HasCancellationLog(lines), "cancellation log missing");
        Require(lines.Any(l => l.Contains("extra", StringComparison.OrdinalIgnoreCase)
            && l.Contains("interromp", StringComparison.OrdinalIgnoreCase))
            || lines.Any(l => l.Contains("limpando", StringComparison.OrdinalIgnoreCase)),
            "cancellation stage details missing from log");
        result["metrics"] = new Dictionary<string, object>
        {
            ["cancelCallMs"] = cancelCallMs, ["completionAfterCancelMs"] = total - cancelReturnedMs
        };
        result["passed"] = true;
        result["detail"] = "extraction cancel: rc=2, cancel callback " + cancelCallMs
            + " ms, completion " + (total - cancelReturnedMs)
            + " ms, no leftovers/output, source preserved";
    }

    static void CancelPrefetch(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-cancel-prefetch");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso1 = Path.Combine(dir, "SLUS-00001.iso"), iso2 = Path.Combine(dir, "SLUS-00002.iso");
        CreateIso(iso1, "PS1", "SLUS-00001", 16 * MiB);
        CreateIso(iso2, "PS1", "SLUS-00002", 16 * MiB);
        string a1 = CreateZip(Path.Combine(input, "SLUS-00001.zip"), iso1, "SLUS-00001.iso");
        string a2 = CreateZip(Path.Combine(input, "SLUS-00002.zip"), iso2, "SLUS-00002.iso");
        string h1 = Sha256(a1), h2 = Sha256(a2);
        var lines = new List<string>();
        var watch = Stopwatch.StartNew();
        long cancelCallMs = -1, cancelReturnedMs = -1;
        bool canceled = false;
        ArchiveReader.TestChunkDelayMs = 15;
        try
        {
            var settings = ProfileSettings(input, output, EncoderProfileKind.Ps1Performance);
            int code = Engine.Run(settings, line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                    if (!canceled && line.StartsWith("Compressing", StringComparison.OrdinalIgnoreCase))
                    {
                        canceled = true;
                        long start = watch.ElapsedMilliseconds;
                        Engine.CancelNow();
                        cancelCallMs = watch.ElapsedMilliseconds - start;
                        cancelReturnedMs = watch.ElapsedMilliseconds;
                    }
                }
            }).GetAwaiter().GetResult();
            Require(code == 2, "prefetch cancellation rc=" + code);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        long total = watch.ElapsedMilliseconds;
        Require(canceled && cancelCallMs < 250, "cancel call blocked during prefetch: " + cancelCallMs);
        Require(total - cancelReturnedMs < 8000, "prefetch cancellation took too long: "
            + (total - cancelReturnedMs));
        Require(Sha256(a1) == h1 && Sha256(a2) == h2, "archive changed on prefetch cancel");
        Require(Directory.GetFiles(output, "*.chd").Length == 0, "output created on prefetch cancel");
        Require(Leftovers(input).Count == 0, "prefetch cancel left native-* directories");
        Require(lines.Any(l => l.Contains("pré-extração", StringComparison.OrdinalIgnoreCase)
            && (l.Contains("interromp", StringComparison.OrdinalIgnoreCase)
                || l.Contains("encerrada", StringComparison.OrdinalIgnoreCase))),
            "prefetch cancellation stage not logged");
        result["metrics"] = new Dictionary<string, object>
        {
            ["cancelCallMs"] = cancelCallMs, ["completionAfterCancelMs"] = total - cancelReturnedMs
        };
        result["passed"] = true;
        result["detail"] = "prefetch cancel: rc=2, cancel callback " + cancelCallMs
            + " ms, completion " + (total - cancelReturnedMs)
            + " ms, no leftovers/output, both sources preserved";
    }

    static void CancelEncoding(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-cancel-encode");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso = Path.Combine(input, "SLUS-00001.iso");
        CreateIso(iso, "PS1", "SLUS-00001", 32 * MiB, patterned: true);
        string before = Sha256(iso);
        var lines = new List<string>();
        var watch = Stopwatch.StartNew();
        long cancelCallMs = -1, cancelReturnedMs = -1;
        bool compressing = false, canceled = false;
        try
        {
            var settings = ProfileSettings(input, output, EncoderProfileKind.Ps1Performance);
            int code = Engine.Run(settings, line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                    if (line.StartsWith("Compressing", StringComparison.OrdinalIgnoreCase))
                        compressing = true;
                    if (compressing && !canceled && line.StartsWith("Etapa:", StringComparison.Ordinal))
                    {
                        canceled = true;
                        long start = watch.ElapsedMilliseconds;
                        Engine.CancelNow();
                        cancelCallMs = watch.ElapsedMilliseconds - start;
                        cancelReturnedMs = watch.ElapsedMilliseconds;
                    }
                }
            }).GetAwaiter().GetResult();
            Require(code == 2, "encoding cancellation rc=" + code);
        }
        finally { ArchiveReader.TestChunkDelayMs = 0; }
        long total = watch.ElapsedMilliseconds;
        Require(canceled && cancelCallMs < 250, "cancel call blocked during encoding: " + cancelCallMs);
        Require(total - cancelReturnedMs < 8000, "encoding cancel took too long");
        Require(Sha256(iso) == before, "source changed on encoding cancel");
        Require(Directory.GetFiles(output, "*.chd").Length == 0, "output created on encoding cancel");
        Require(Directory.GetFiles(output, ".chdopt-*.tmp").Length == 0, "pending output left on encoding cancel");
        Require(Leftovers(input).Count == 0, "encoding cancel left native-* directories");
        result["metrics"] = new Dictionary<string, object>
        {
            ["cancelCallMs"] = cancelCallMs, ["completionAfterCancelMs"] = total - cancelReturnedMs
        };
        result["passed"] = true;
        result["detail"] = "encoding cancel: rc=2, cancel callback " + cancelCallMs
            + " ms, completion " + (total - cancelReturnedMs)
            + " ms, no partial/pending output, source preserved";
    }

    static void CancelVerify(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-cancel-verify");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso = Path.Combine(input, "SLUS-00001.iso");
        CreateIso(iso, "PS1", "SLUS-00001", 1 * MiB);
        string before = Sha256(iso);
        var lines = new List<string>();
        var watch = Stopwatch.StartNew();
        long cancelCallMs = -1, cancelReturnedMs = -1;
        bool canceled = false;
        var settings = ProfileSettings(input, output, EncoderProfileKind.Ps1Performance);
        int code = Engine.Run(settings, line =>
        {
            lock (lines)
            {
                lines.Add(line);
                if (!canceled && line.StartsWith("Verifying:", StringComparison.OrdinalIgnoreCase))
                {
                    canceled = true;
                    long start = watch.ElapsedMilliseconds;
                    Engine.CancelNow();
                    cancelCallMs = watch.ElapsedMilliseconds - start;
                    cancelReturnedMs = watch.ElapsedMilliseconds;
                }
            }
        }).GetAwaiter().GetResult();
        long total = watch.ElapsedMilliseconds;
        Require(code == 2, "verify cancellation rc=" + code);
        Require(canceled && cancelCallMs < 250, "cancel call blocked during verification");
        Require(total - cancelReturnedMs < 8000, "verify cancel took too long");
        Require(Sha256(iso) == before, "source changed on verify cancel");
        Require(Directory.GetFiles(output, "*.chd").Length == 0, "output published on verify cancel");
        Require(Directory.GetFiles(output, ".chdopt-*.tmp").Length == 0, "pending output left on verify cancel");
        Require(Leftovers(input).Count == 0, "verify cancel left native-* directories");
        result["metrics"] = new Dictionary<string, object>
        {
            ["cancelCallMs"] = cancelCallMs, ["completionAfterCancelMs"] = total - cancelReturnedMs
        };
        result["passed"] = true;
        result["detail"] = "verification cancel: rc=2, no output/pending/leftovers, source preserved";
    }

    static void CancelPostVerify(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-cancel-post");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        string iso = Path.Combine(input, "SLUS-00001.iso");
        CreateIso(iso, "PS1", "SLUS-00001", 1 * MiB);
        string before = Sha256(iso);
        var lines = new List<string>();
        bool canceled = false;
        var settings = ProfileSettings(input, output, EncoderProfileKind.Ps1Performance);
        int code = Engine.Run(settings, line =>
        {
            lock (lines)
            {
                lines.Add(line);
                if (!canceled && line.StartsWith("Saved:", StringComparison.OrdinalIgnoreCase))
                {
                    canceled = true;
                    Engine.CancelNow();
                }
            }
        }).GetAwaiter().GetResult();
        Require(canceled, "post-verify cancel stage not reached");
        Require(code == 0 || code == 2, "unexpected post-verify cancel rc=" + code);
        var chds = Directory.GetFiles(output, "*.chd");
        Require(chds.Length == 1 && new FileInfo(chds[0]).Length > 0,
            "verified CHD not preserved on late cancellation");
        Require(Sha256(iso) == before, "source changed on late cancel");
        Require(Directory.GetFiles(output, ".chdopt-*.tmp").Length == 0, "pending output left on late cancel");
        Require(Leftovers(input).Count == 0, "late cancel left native-* directories");
        result["passed"] = true;
        result["detail"] = "late/post-verify cancellation preserves verified CHD, cleans temps, source intact";
    }

    static void PreferencesRestore(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-prefs");
        string path = Path.Combine(dir, "preferences.json");
        string input = Path.Combine(dir, "missing-input");
        string output = Path.Combine(dir, "missing-output");
        var explicitFiles = new[] { Path.Combine(dir, "a.iso"), Path.Combine(dir, "b.cue") };
        var prefs = new AppPreferences
        {
            Input = input, Output = output, ExplicitFiles = explicitFiles.ToList(),
            AutoIdentify = false, Online = true, LoadCovers = false,
            SchemaVersion = 2
        };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        Require(existed && !migrated && error.Length == 0, "preferences reload error");
        Require(loaded.Input == input && loaded.Output == output, "missing paths were erased");
        Require(loaded.ExplicitFiles.SequenceEqual(explicitFiles), "explicit files not persisted");
        Require(!loaded.AutoIdentify && loaded.Online && !loaded.LoadCovers,
            "online option round trip failed");
        Require(loaded.SchemaVersion == 2, "schema version changed");
        Require(AppPreferences.MissingPaths(loaded).Count == 2, "missing paths not reported");
        string legacyPath = Path.Combine(dir, "legacy.json");
        File.WriteAllText(legacyPath, "{\"Input\":\"" + input.Replace("\\", "\\\\")
            + "\",\"Output\":\"" + output.Replace("\\", "\\\\")
            + "\",\"Online\":true}");
        var legacy = AppPreferences.LoadOrNew(legacyPath, out existed, out migrated, out error);
        Require(existed && migrated && legacy.ExplicitFiles != null && legacy.ExplicitFiles.Count == 0
            && legacy.AutoIdentify && legacy.LoadCovers, "legacy preferences migration mismatch");
        result["passed"] = true;
        result["detail"] = "explicit files and missing paths persisted without erasure; schema 2 migration OK";
    }

    static void Changelog(Dictionary<string, object> result)
    {
        var data = JsonData.ReadResource<Dictionary<string, string[]>>("changelog.json");
        foreach (string language in new[] { "en", "pt-BR" })
        {
            var lines = data[language];
            int start = Array.FindIndex(lines, l => l.StartsWith("DiscForge CHD 2.8.0 —", StringComparison.Ordinal));
            Require(start == 0, language + ": 2.8.0 entry missing");
            var current = new List<string>();
            for (int i = start; i < lines.Length; i++)
            {
                if (i > start && Regex.IsMatch(lines[i], @"^(2\.\d+\.\d+\s+—|DiscForge CHD \d+\.\d+\.\d+)"))
                    break;
                current.Add(lines[i]);
            }
            var bullets = current.Where(l => l.StartsWith("• ", StringComparison.Ordinal)).ToList();
            Require(bullets.Count == 10, language + ": expected exactly 10 topics, got " + bullets.Count);
            Require(current.Any(l => l.StartsWith("DiscForge CHD 2.8.0 — ", StringComparison.Ordinal)),
                language + ": release entry title missing");
            Require(current.All(l => !Regex.IsMatch(l, @"\bP\d\.\d|\b\d+/\d+ tests?\b|phase|fase",
                RegexOptions.IgnoreCase)), language + ": internal phase/test detail leaked into changelog");
            Require(lines.Any(l => l.StartsWith("2.7.0 — ", StringComparison.Ordinal)),
                language + ": stable 2.7.0 history missing");
            Require(!lines.Any(l => l.StartsWith("P1.", StringComparison.Ordinal)),
                language + ": previous phase entries still present");
        }
        result["passed"] = true;
        result["detail"] = "DiscForge CHD 2.8.0 release entry with exactly 10 PT/EN topics, stable 2.7.0 history preserved";
    }

    static void SettingsTranslations(Dictionary<string, object> result)
    {
        var pt = JsonData.ReadResource<Dictionary<string, string>>("pt-BR.json");
        foreach (string key in new[]
        {
            "General", "Conversion", "Metadata and covers", "Advanced",
            "Canceling: stopping current conversion…", "Canceling: stopping helper processes...",
            "Canceling: cleaning temporary files...", "Closing: canceling active conversion and cleaning temporary files…",
            "saved file unavailable", "Queue analyzed: "
        })
        {
            Require(pt.ContainsKey(key) && !string.IsNullOrWhiteSpace(pt[key]),
                "missing PT-BR translation: " + key);
            Require(Localization.T(key).Length > 0, "localization lookup failed: " + key);
        }
        result["passed"] = true;
        result["detail"] = "settings sections, cancellation/close states and queue restore strings localized EN/PT";
    }

    static void QueueCancel(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p13-queue-cancel");
        string input = Path.Combine(dir, "input"), output = Path.Combine(dir, "output");
        Directory.CreateDirectory(input); Directory.CreateDirectory(output);
        for (int i = 0; i < 2000; i++)
            File.WriteAllBytes(Path.Combine(input, $"fake-{i:D4}.chd"), new byte[64]);
        using var cts = new CancellationTokenSource();
        var watch = Stopwatch.StartNew();
        Task<bool> task = Task.Run(() =>
        {
            try
            {
                QueueAnalyzer.AnalyzeFolder(input, output, Path.Combine(input, "temp"), cts.Token);
                return false;
            }
            catch (OperationCanceledException) { return true; }
        });
        Thread.Sleep(10);
        long cancelStart = watch.ElapsedMilliseconds;
        cts.Cancel();
        Require(task.Wait(TimeSpan.FromSeconds(8)), "queue analysis did not stop after cancellation");
        long stopMs = watch.ElapsedMilliseconds - cancelStart;
        Require(task.Result, "queue analysis was not cancelled");
        Require(stopMs < 4000, "queue analysis cancellation took too long: " + stopMs + " ms");
        result["metrics"] = new Dictionary<string, object> { ["cancelStopMs"] = stopMs };
        result["passed"] = true;
        result["detail"] = "queue analysis cancellation stopped helper scan in " + stopMs + " ms";
    }

    static void ProfileNotes(Dictionary<string, object> result)
    {
        var audit = EncoderProfiles.CatalogAudit();
        Require(audit.Ok, "profile catalog audit failed: " + audit.Detail);
        var byKind = EncoderProfiles.All.ToDictionary(p => p.Kind, p => p.DescriptionKey);
        Require(byKind[EncoderProfileKind.Ps1Performance].Contains("modern emulators"),
            "PS1 performance compatibility caveat missing");
        Require(byKind[EncoderProfileKind.Ps2Performance].Contains("modern emulators"),
            "PS2 performance compatibility caveat missing");
        Require(byKind[EncoderProfileKind.Ps1Smallest].Contains("wide modern compatibility"),
            "PS1 smallest compatibility note missing");
        Require(byKind[EncoderProfileKind.Ps2Smallest].Contains("wide modern compatibility"),
            "PS2 smallest compatibility note missing");
        Require(byKind[EncoderProfileKind.LegacyV4].Contains("legacy readers"),
            "legacy profile compatibility note missing");
        var pt = JsonData.ReadResource<Dictionary<string, string>>("pt-BR.json");
        foreach (string key in new[]
        {
            "CD · cdzs · fastest · CHD v5 · modern emulators (zstd support)",
            "CD · 4 codecs · usually smaller, slower (content-dependent) · CHD v5 · wide modern compatibility",
            "CD/DVD · zstd · fastest · CHD v5 · modern emulators (zstd support)",
            "CD/DVD · 4 codecs · usually smaller, slower (content-dependent) · CHD v5 · wide modern compatibility",
            "CD/DVD · DEFLATE wrapper · old devices · legacy readers"
        })
            Require(pt.ContainsKey(key), "missing PT-BR profile description: " + key);
        result["passed"] = true;
        result["detail"] = "six profiles unchanged with zstd/modern/legacy compatibility caveats in EN/PT";
    }
}
