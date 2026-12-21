using System.Text.Json;
using SharpCompress.Common;

/// <summary>Deterministic non-graphical P1.1 self-tests used by the permanent Python suite.</summary>
static class P11Tests
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    const long MiB = 1024L * 1024;

    public static int Run(string testCase, string outputPath, string fixtureDir)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "policy": Policy(result, outputPath); break;
                case "limits": Limits(result, fixtureDir); break;
                case "log": Log(result); break;
                case "queues": Queues(result, outputPath); break;
                case "retry": Retry(result); break;
                default: throw new ArgumentException("Unknown P1.1 self-test: " + testCase);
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

    static void Policy(Dictionary<string, object> result, string outputPath)
    {
        long gib = 1024 * MiB;
        var tiers = new Dictionary<long, long>
        {
            [0] = 128 * MiB,
            [2 * gib] = 128 * MiB,
            [4 * gib] = 128 * MiB,
            [8 * gib] = 256 * MiB,
            [16 * gib] = 256 * MiB,
            [64 * gib] = 256 * MiB
        };
        foreach (var pair in tiers)
        {
            long got = ExtractionMemoryPolicy.AutoLimitBytes(pair.Key);
            if (got != pair.Value)
                throw new Exception("auto tier RAM=" + pair.Key + " got " + got + " want " + pair.Value);
        }
        if (ExtractionMemoryPolicy.ValidateManual(512, 8 * gib).Length == 0)
            throw new Exception("512 MiB accepted with 8 GiB RAM");
        if (ExtractionMemoryPolicy.ValidateManual(512, 0).Length == 0)
            throw new Exception("512 MiB accepted with unknown RAM");
        if (ExtractionMemoryPolicy.ApplyAtStartup(512, 8 * gib) == 512 * MiB)
            throw new Exception("512 MiB applied below 16 GiB despite defense-in-depth gate");
        if (ExtractionMemoryPolicy.ValidateManual(512, 16 * gib).Length != 0)
            throw new Exception("512 MiB rejected with 16 GiB RAM");
        if (ExtractionMemoryPolicy.ValidateManual(999, 16 * gib).Length == 0)
            throw new Exception("invalid manual limit accepted");
        if (ExtractionMemoryPolicy.ValidateManual(0, 0).Length != 0)
            throw new Exception("auto rejected");
        long applied = ExtractionMemoryPolicy.ApplyAtStartup(0, 8 * gib);
        if (applied != 256 * MiB || DictionarySizeLimits.Lzma2 != 256 * MiB
            || DictionarySizeLimits.Lzma != 256 * MiB)
            throw new Exception("startup apply mismatch: " + applied);
        long applied512 = ExtractionMemoryPolicy.ApplyAtStartup(512, 16 * gib);
        if (applied512 != 512 * MiB || DictionarySizeLimits.Lzma2 != 512 * MiB)
            throw new Exception("manual 512 apply mismatch");
        ExtractionMemoryPolicy.ApplyAtStartup(0);
        // Persistence round trip for the new preference (schema 2, additive).
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".", "p11-prefs");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preferences.json");
        var prefs = new AppPreferences { ExtractionLimitMiB = 256 };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        if (!existed || migrated || error.Length != 0 || loaded.ExtractionLimitMiB != 256)
            throw new Exception("extraction limit persistence mismatch");
        result["passed"] = true;
        result["detail"] = "RAM tiers 128/256 MiB, manual validation incl. 512 MiB>=16GiB gate, "
            + "process-wide apply, persistence OK";
    }

    static string PatternSha256(long size, int seed)
    {
        byte[] block = new byte[65536];
        for (int i = 0; i < block.Length; i++)
            block[i] = (byte)(((i >> 12) + seed * 31 + (i % 251)) & 0xFF);
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var stream = new MemoryStream();
        long full = size / block.Length;
        for (long i = 0; i < full; i++) stream.Write(block, 0, block.Length);
        int rest = (int)(size % block.Length);
        if (rest > 0) stream.Write(block, 0, rest);
        stream.Position = 0;
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    static string FileSha256(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    static void Limits(Dictionary<string, object> result, string fixtureDir)
    {
        string work = Path.Combine(fixtureDir, "p11-limit-work");
        try
        {
            LimitsCore(result, fixtureDir, work);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
        }
    }

    static void LimitsCore(Dictionary<string, object> result, string fixtureDir, string work)
    {
        string dict128 = Path.Combine(fixtureDir, "lzma2-dict128.7z");
        string dict32 = Path.Combine(fixtureDir, "lzma2-dict32.7z");
        string dict64Small = Path.Combine(fixtureDir, "lzma2-dict64-small.7z");
        if (!File.Exists(dict128) || !File.Exists(dict32) || !File.Exists(dict64Small))
            throw new Exception("synthetic LZMA2 fixtures missing in " + fixtureDir);
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var messages = new List<string>();
        var reader = new ArchiveReader(line => { lock (messages) messages.Add(line); });

        // Boundary: former 64 MiB default must fail with the new clear message.
        ExtractionMemoryPolicy.ApplyAtStartup(64);
        if (DictionarySizeLimits.Lzma2 != 64 * MiB)
            throw new Exception("64 MiB manual apply failed");
        string failOut = Path.Combine(work, "fail64");
        Directory.CreateDirectory(failOut);
        try
        {
            reader.ExtractAsync(dict128, failOut).GetAwaiter().GetResult();
            throw new Exception("dict128 unexpectedly extracted at 64 MiB limit");
        }
        catch (IOException ex)
        {
            if (!ex.Message.Contains("67108864")
                || !ex.Message.Contains("does not necessarily")
                || !ex.Message.Contains("não significa necessariamente"))
                throw new Exception("limit message mismatch: " + ex.Message);
            if (File.Exists(Path.Combine(failOut, "entry0.bin")))
                throw new Exception("partial output retained after limit failure");
        }

        // The exact +1 byte case still fails (reported need tracks the growth step):
        // raising the limit by one byte does not fix genuinely larger dictionaries.
        DictionarySizeLimits.Lzma2 = 67108865;
        string plusOneOut = Path.Combine(work, "fail64plus1");
        Directory.CreateDirectory(plusOneOut);
        try
        {
            reader.ExtractAsync(dict128, plusOneOut).GetAwaiter().GetResult();
            throw new Exception("dict128 unexpectedly extracted at 64 MiB+1 limit");
        }
        catch (IOException ex)
        {
            if (!ex.Message.Contains("67108865") || !ex.Message.Contains("67108866"))
                throw new Exception("64 MiB+1 boundary message mismatch: " + ex.Message);
        }

        // 128 MiB policy extracts the same archive completely and byte-identically.
        // (Applying 128 here also rewrites both limits after the raw +1 assignment
        // above, so later 64 MiB assertions run at exactly 64 MiB.)
        ExtractionMemoryPolicy.ApplyAtStartup(128);
        string okOut = Path.Combine(work, "ok128");
        Directory.CreateDirectory(okOut);
        reader.ExtractAsync(dict128, okOut).GetAwaiter().GetResult();
        string extracted = Path.Combine(okOut, "entry0.bin");
        if (!File.Exists(extracted) || new FileInfo(extracted).Length != 72L * MiB)
            throw new Exception("dict128 extraction size mismatch");
        if (FileSha256(extracted) != PatternSha256(72 * MiB, 7))
            throw new Exception("dict128 payload hash mismatch");

        // Declared dictionary equal to the limit with a small payload extracts fine.
        ExtractionMemoryPolicy.ApplyAtStartup(64);
        if (DictionarySizeLimits.Lzma2 != 64 * MiB)
            throw new Exception("exact 64 MiB apply failed after +1 raw assignment");
        string small64Out = Path.Combine(work, "ok64small");
        Directory.CreateDirectory(small64Out);
        reader.ExtractAsync(dict64Small, small64Out).GetAwaiter().GetResult();
        string small64 = Path.Combine(small64Out, "entry0.bin");
        if (FileSha256(small64) != PatternSha256(8 * MiB, 3))
            throw new Exception("dict64-small payload hash mismatch");

        // Below-limit archive works at the former default too; no redundant engine line.
        messages.Clear();
        string smallOut = Path.Combine(work, "ok32");
        Directory.CreateDirectory(smallOut);
        reader.ExtractAsync(dict32, smallOut).GetAwaiter().GetResult();
        string small = Path.Combine(smallOut, "entry0.bin");
        if (FileSha256(small) != PatternSha256(8 * MiB, 3))
            throw new Exception("dict32 payload hash mismatch");
        if (messages.Any(m => m.Contains("SharpCompress")))
            throw new Exception("redundant SharpCompress extraction line still emitted");

        // Free-space precheck rejects before writing when the destination is full.
        ArchiveReader.FreeSpaceForTest = _ => 0;
        try
        {
            string spaceOut = Path.Combine(work, "nospace");
            Directory.CreateDirectory(spaceOut);
            reader.ExtractAsync(dict32, spaceOut).GetAwaiter().GetResult();
            throw new Exception("extraction proceeded with zero free space");
        }
        catch (IOException ex) when (ex.Message.Contains("Not enough free space"))
        {
        }
        finally
        {
            ArchiveReader.FreeSpaceForTest = null;
        }

        // Free-space edge paths: an unknown (negative) total must skip the check even
        // when free space is zero, and a near-MaxValue total must saturate and reject
        // instead of wrapping negative and silently passing.
        ArchiveReader.FreeSpaceForTest = _ => 0;
        try
        {
            ArchiveReader.EnsureFreeSpace(work, -1);
        }
        finally
        {
            ArchiveReader.FreeSpaceForTest = null;
        }
        ArchiveReader.FreeSpaceForTest = _ => long.MaxValue - 1;
        try
        {
            bool rejected = false;
            try
            {
                ArchiveReader.EnsureFreeSpace(work, long.MaxValue - 1);
            }
            catch (IOException ex) when (ex.Message.Contains(long.MaxValue.ToString(
                System.Globalization.CultureInfo.InvariantCulture)))
            {
                rejected = true;
            }
            if (!rejected)
                throw new Exception("near-MaxValue free-space requirement did not saturate and reject");
        }
        finally
        {
            ArchiveReader.FreeSpaceForTest = null;
        }
        ExtractionMemoryPolicy.ApplyAtStartup(0);
        result["passed"] = true;
        result["detail"] = "64 MiB boundary and 64 MiB+1 fail with bilingual message and no partial file; "
            + "dict64-small ok at 64 MiB; 128 MiB extracts dict128 byte-identical; space precheck ok";
    }

    static void Log(Dictionary<string, object> result)
    {
        string countersPt = "Lote PS2: 50.0% (1/2) | Sucessos: 1 | Existentes: 0 | Erros: 0";
        string profilePt = "Profile: PS2 Performance | CHD v5 | verificação: ativada | threads: 16 (auto)";
        Localization.SetLanguage("en");
        string en = MainWindow.TranslateReport(countersPt);
        if (!en.StartsWith("Batch") || !en.Contains("Successes: 1") || !en.Contains("Existing: 0")
            || !en.Contains("Errors: 0") || en.Contains("Sucessos"))
            throw new Exception("EN counters mismatch: " + en);
        string enProfile = MainWindow.TranslateReport(profilePt);
        if (!enProfile.Contains("verification: enabled") || enProfile.Contains("verificação"))
            throw new Exception("EN profile mismatch: " + enProfile);
        Localization.SetLanguage("pt-BR");
        string pt = MainWindow.TranslateReport(countersPt);
        if (!pt.StartsWith("Lote") || !pt.Contains("Sucessos: 1") || pt.Contains("Successes:"))
            throw new Exception("PT counters mismatch: " + pt);
        string ptProfile = MainWindow.TranslateReport(profilePt);
        if (!ptProfile.Contains("verificação: ativada") || ptProfile.Contains("verification: enabled"))
            throw new Exception("PT profile mismatch: " + ptProfile);
        Localization.SetLanguage("en");
        string engineLine = "Extraction memory: limit 256 MiB (auto)";
        string pipelineLine = "Pipeline: sequential with controlled pre-extraction (depth 1)";
        string enEngine = MainWindow.TranslateReport(engineLine);
        if (!enEngine.StartsWith("Extraction memory: limit 256 MiB (auto)"))
            throw new Exception("EN engine line mismatch: " + enEngine);
        string enPipeline = MainWindow.TranslateReport(pipelineLine);
        if (!enPipeline.StartsWith("Pipeline: sequential"))
            throw new Exception("EN pipeline line mismatch: " + enPipeline);
        Localization.SetLanguage("pt-BR");
        string ptEngine = MainWindow.TranslateReport(engineLine);
        if (!ptEngine.StartsWith("Memória de extração: limite 256 MiB (automático)"))
            throw new Exception("PT engine line mismatch: " + ptEngine);
        string ptPipeline = MainWindow.TranslateReport(pipelineLine);
        if (!ptPipeline.StartsWith("Pipeline: sequencial com pré-extração"))
            throw new Exception("PT pipeline line mismatch: " + ptPipeline);
        if (ActivityLog.Classify("Preferences: Preferences migrated to schema 2.") != LogSeverity.Info)
            throw new Exception("migration success must classify as INFO");
        if (ActivityLog.Classify("ERROR: synthetic") != LogSeverity.Error)
            throw new Exception("error classification regressed");
        if (ActivityLog.Classify("Conversion cancelled; original files preserved.") != LogSeverity.Warning)
            throw new Exception("stop-now cancellation must classify as WARN");
        Localization.SetLanguage("en");
        if (MainWindow.TranslateReport("Conversion cancelled; original files preserved.")
                != "Conversion cancelled; original files preserved.")
            throw new Exception("EN cancellation rendering mismatch");
        Localization.SetLanguage("pt-BR");
        if (MainWindow.TranslateReport("Conversion cancelled; original files preserved.")
                != "Conversão cancelada; arquivos originais preservados.")
            throw new Exception("PT cancellation rendering mismatch");
        Localization.SetLanguage("en");
        result["passed"] = true;
        result["detail"] = "EN/PT composite log lines, verification flag, migration INFO classification OK";
    }

    static void Retry(Dictionary<string, object> result)
    {
        var items = new List<QueueItem>
        {
            new() { Path = @"C:\games\a.iso" },
            new() { Path = @"C:\games\b.iso" },
            new() { Path = @"C:\games\b.iso" },
            new() { Path = "" },
            new() { Path = @"C:\games\e.iso" }
        };
        var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { @"c:\GAMES\E.ISO", @"C:\games\b.iso", @"C:\games\missing.iso" };
        var paths = MainWindow.RetryPathsFor(items, failed);
        var expected = new List<string> { @"C:\games\b.iso", @"C:\games\e.iso" };
        if (!paths.SequenceEqual(expected))
            throw new Exception("retry selection mismatch: " + string.Join(",", paths));
        result["passed"] = true;
        result["detail"] = "failed-only retry selection by path: queue order, deduped, unknown/empty filtered";
    }

    static void Queues(Dictionary<string, object> result, string outputPath)
    {
        string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".", "p11-queue");
        try
        {
            QueuesCore(result, root);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch (Exception) { }
        }
    }

    static void QueuesCore(Dictionary<string, object> result, string root)
    {
        var counts = new List<(int Expected, int Got, int Canonical)>();
        foreach (int n in new[] { 100, 642, 1000, 5000 })
        {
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
            if (items.Count != n)
                throw new Exception("queue " + n + ": analyzed count " + items.Count);
            var ordered = items.OrderBy(i => MediaFiles.NaturalSortKey(i.Path),
                StringComparer.OrdinalIgnoreCase).Select(i => i.Path).ToList();
            if (!ordered.SequenceEqual(items.Select(i => i.Path)))
                throw new Exception("queue " + n + ": analysis order is not deterministic natural order");
            var doubled = files.Concat(files).ToList();
            var canonical = QueueAnalyzer.CanonicalQueueFiles(doubled);
            if (canonical.Count != n)
                throw new Exception("queue " + n + ": canonical dedupe count " + canonical.Count);
            counts.Add((n, items.Count, canonical.Count));
        }
        // Folder-scan path at the real queue size (642 entries).
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        for (int i = 0; i < 642; i++)
            File.WriteAllBytes(Path.Combine(root, "Game " + i.ToString("D4") + ".iso"), new byte[2048]);
        var folderItems = QueueAnalyzer.AnalyzeFolder(root, "", Path.Combine(root, "temp-nonexistent"));
        if (folderItems.Count != 642)
            throw new Exception("folder scan 642: count " + folderItems.Count);
        var folderOrdered = folderItems.OrderBy(x => MediaFiles.NaturalSortKey(x.Path),
            StringComparer.OrdinalIgnoreCase).Select(x => x.Path).ToList();
        if (!folderOrdered.SequenceEqual(folderItems.Select(x => x.Path)))
            throw new Exception("folder scan 642: order is not deterministic natural order");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        result["passed"] = true;
        result["detail"] = string.Join("; ",
            counts.Select(c => c.Expected + " entries -> analyzed " + c.Got + ", canonical " + c.Canonical));
    }
}
