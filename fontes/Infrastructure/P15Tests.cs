using System.IO.Compression;
using System.Text.Json;

/// <summary>Deterministic non-graphical P1.5/P1.6 self-tests: cover sidecar,
/// custom profiles, CHDman preference/fallback, effective configuration log,
/// viewer metadata/fitting and security/preference hardening.</summary>
static class P15Tests
{
    const int MiB = 1024 * 1024;
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(string testCase, string outputPath)
    {
        var result = new Dictionary<string, object> { ["passed"] = false, ["detail"] = "" };
        try
        {
            switch (testCase)
            {
                case "cover_sidecar": CoverSidecar(result, outputPath); break;
                case "custom_profiles": CustomProfiles(result, outputPath); break;
                case "chdman_selection": ChdmanSelection(result, outputPath); break;
                case "configuration_log": ConfigurationLogTest(result); break;
                case "audit_paths": AuditPaths(result, outputPath); break;
                case "viewer_info": ViewerInfo(result); break;
                case "preferences": Preferences(result, outputPath); break;
                default: throw new ArgumentException("Unknown P1.5/P1.6 self-test: " + testCase);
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

    static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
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

    static void CreateIso(string path, string system, string serial, long sizeBytes = 32768)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        byte[] sectors = new byte[32 * 2048];
        int pvd = 16 * 2048;
        sectors[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(sectors, pvd + 1);
        sectors[pvd + 6] = 1;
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
        if (sizeBytes > sectors.Length) stream.SetLength(Math.Max(sizeBytes, sectors.Length));
    }

    static byte[] TinyJpeg()
    {
        // Marker-valid minimal JPEG accepted by CoverImageValidator (SOF0 + SOS + EOI).
        var bytes = new List<byte> { 0xFF, 0xD8 };
        bytes.AddRange(new byte[] { 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x02, 0x00, 0x02, 0x03,
            0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00 });
        bytes.AddRange(new byte[] { 0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00,
            0x00, 0x3F, 0x00 });
        bytes.AddRange(new byte[] { 0x11, 0x22, 0x33, 0x44 });
        bytes.AddRange(new byte[] { 0xFF, 0xD9 });
        return bytes.ToArray();
    }

    static byte[] TinyPng()
    {
        // Valid 1x1 RGB PNG with CRC-checked chunks.
        static uint Crc(byte[] data, int offset, int length)
        {
            uint crc = 0xFFFFFFFF;
            for (int i = 0; i < length; i++)
            {
                crc ^= data[offset + i];
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return ~crc;
        }
        static void Chunk(MemoryStream target, string type, byte[] payload)
        {
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            byte[] length = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
            target.Write(length);
            target.Write(typeBytes);
            target.Write(payload);
            byte[] crcInput = new byte[4 + payload.Length];
            typeBytes.CopyTo(crcInput, 0);
            payload.CopyTo(crcInput, 4);
            byte[] crc = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(crcInput, 0, crcInput.Length));
            target.Write(crc);
        }
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0, 4), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4, 4), 1);
        ihdr[8] = 8; ihdr[9] = 2;
        Chunk(output, "IHDR", ihdr);
        byte[] raw = { 0, 10, 20, 30 };
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(raw, 0, raw.Length);
        Chunk(output, "IDAT", compressed.ToArray());
        Chunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    static EncoderSettings Settings(string input, string output, bool saveCover, Func<GameInfo, LoadedCover> provider)
    {
        var settings = new EncoderSettings
        {
            Input = input, Output = output, Online = false, Delete = false, SaveCover = saveCover,
            ChdmanPath = "", ThreadsAuto = true, Threads = Math.Max(1, Environment.ProcessorCount),
            CoverProvider = provider
        };
        EncoderProfiles.ApplyPreset(settings, EncoderProfileKind.Ps1Performance);
        settings.SaveCover = saveCover;
        settings.CoverProvider = provider;
        settings.Online = false;
        settings.Delete = false;
        return settings;
    }

    static int RunConversion(EncoderSettings settings, List<string> lines)
    {
        var collected = new List<string>();
        int code = Engine.Run(settings, line => { lock (collected) collected.Add(line); }).GetAwaiter().GetResult();
        lock (collected) lines.AddRange(collected);
        return code;
    }

    static void CoverSidecar(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p15-cover");
        string iso = Path.Combine(dir, "SLUS-00001.iso");
        CreateIso(iso, "PS1", "SLUS-00001");
        string before = Sha256(iso);
        byte[] jpeg = TinyJpeg();
        byte[] png = TinyPng();
        Require(CoverImageValidator.TryInspect(jpeg, out int jw, out int jh, out string jd),
            "test JPEG fixture invalid: " + jd);
        Require(CoverImageValidator.TryInspect(png, out int pw, out int ph, out string pd),
            "test PNG fixture invalid: " + pd);
        Require(CoverImageValidator.DetectFormat(jpeg) == "jpg" && CoverImageValidator.DetectFormat(png) == "png",
            "format detection mismatch");

        // Default off: provider must not be used and no sidecar appears.
        string offIn = Path.Combine(dir, "off-in"), offOut = Path.Combine(dir, "off-out");
        Directory.CreateDirectory(offIn); Directory.CreateDirectory(offOut);
        string offIso = Path.Combine(offIn, "SLUS-00001.iso");
        File.Copy(iso, offIso);
        bool providerCalled = false;
        var offLines = new List<string>();
        int offCode = RunConversion(Settings(offIn, offOut, false, _ =>
        {
            providerCalled = true;
            return new LoadedCover { Bytes = jpeg, Format = "jpg", Width = jw, Height = jh };
        }), offLines);
        Require(offCode == 0, "off conversion failed rc=" + offCode);
        Require(!providerCalled, "cover provider called when saving disabled");
        Require(Directory.GetFiles(offOut, "*.jpg").Length == 0 && Directory.GetFiles(offOut, "*.png").Length == 0,
            "cover file written when saving disabled");

        // Enabled JPEG: sidecar same base name, exact bytes, success logged, atomic temp cleaned.
        string onIn = Path.Combine(dir, "on-in"), onOut = Path.Combine(dir, "on-out");
        Directory.CreateDirectory(onIn); Directory.CreateDirectory(onOut);
        string onIso = Path.Combine(onIn, "SLUS-00001.iso");
        File.Copy(iso, onIso);
        string isoBeforeOn = Sha256(onIso);
        var jpegLines = new List<string>();
        int jpegCode = RunConversion(Settings(onIn, onOut, true, _ =>
            new LoadedCover { Bytes = jpeg, Format = "jpg", Provider = "Test Provider", Width = jw, Height = jh }),
            jpegLines);
        Require(jpegCode == 0, "JPEG cover conversion failed rc=" + jpegCode);
        string chd = Directory.GetFiles(onOut, "*.chd").Single();
        string jpgSidecar = Path.ChangeExtension(chd, ".jpg");
        Require(File.Exists(jpgSidecar), "JPEG sidecar missing: " + jpgSidecar);
        Require(File.ReadAllBytes(jpgSidecar).SequenceEqual(jpeg), "JPEG sidecar bytes differ");
        Require(Sha256(onIso) == isoBeforeOn, "source changed during cover conversion");
        Require(jpegLines.Any(l => l.StartsWith("Cover saved: ", StringComparison.Ordinal)
            && l.Contains(Path.GetFileName(jpgSidecar), StringComparison.OrdinalIgnoreCase)),
            "cover save success not logged");
        Require(Directory.GetFiles(onOut, ".chdcov-*.tmp").Length == 0, "cover temp file left");

        // Existing sidecar is never overwritten.
        byte[] sentinel = Encoding.ASCII.GetBytes("existing-sidecar-must-stay");
        File.WriteAllBytes(jpgSidecar, sentinel);
        File.Delete(chd);
        var existsLines = new List<string>();
        int existsCode = RunConversion(Settings(onIn, onOut, true, _ =>
            new LoadedCover { Bytes = jpeg, Format = "jpg", Width = jw, Height = jh }), existsLines);
        Require(existsCode == 0, "existing sidecar conversion failed rc=" + existsCode);
        Require(File.ReadAllBytes(jpgSidecar).SequenceEqual(sentinel), "existing cover was overwritten");
        Require(existsLines.Any(l => l.Contains("cover not saved because the destination already exists",
            StringComparison.OrdinalIgnoreCase)), "existing sidecar skip not logged");
        Require(Directory.GetFiles(onOut, "*.jpg").Length == 1, "duplicate JPEG sidecar created");

        // PNG format: real extension .png and exact bytes.
        string pngIn = Path.Combine(dir, "png-in"), pngOut = Path.Combine(dir, "png-out");
        Directory.CreateDirectory(pngIn); Directory.CreateDirectory(pngOut);
        File.Copy(iso, Path.Combine(pngIn, "SLUS-00001.iso"));
        var pngLines = new List<string>();
        int pngCode = RunConversion(Settings(pngIn, pngOut, true, _ =>
            new LoadedCover { Bytes = png, Format = "png", Width = pw, Height = ph }), pngLines);
        Require(pngCode == 0, "PNG cover conversion failed rc=" + pngCode);
        string pngChd = Directory.GetFiles(pngOut, "*.chd").Single();
        string pngSidecar = Path.ChangeExtension(pngChd, ".png");
        Require(File.Exists(pngSidecar) && File.ReadAllBytes(pngSidecar).SequenceEqual(png),
            "PNG sidecar missing/different");
        Require(pngLines.Any(l => l.StartsWith("Cover saved: ", StringComparison.Ordinal)),
            "PNG cover save not logged");

        // Unavailable/invalid cover never interrupts conversion; failure is logged.
        string missIn = Path.Combine(dir, "miss-in"), missOut = Path.Combine(dir, "miss-out");
        Directory.CreateDirectory(missIn); Directory.CreateDirectory(missOut);
        File.Copy(iso, Path.Combine(missIn, "SLUS-00001.iso"));
        var missLines = new List<string>();
        int missCode = RunConversion(Settings(missIn, missOut, true, _ => null), missLines);
        Require(missCode == 0 && Directory.GetFiles(missOut, "*.chd").Length == 1,
            "unavailable cover interrupted conversion");
        Require(missLines.Any(l => l.Contains("cover unavailable", StringComparison.OrdinalIgnoreCase)),
            "unavailable cover not logged");
        Require(Directory.GetFiles(missOut, "*.jpg").Length == 0 && Directory.GetFiles(missOut, "*.png").Length == 0,
            "cover file written when unavailable");

        string invalidIn = Path.Combine(dir, "invalid-in"), invalidOut = Path.Combine(dir, "invalid-out");
        Directory.CreateDirectory(invalidIn); Directory.CreateDirectory(invalidOut);
        File.Copy(iso, Path.Combine(invalidIn, "SLUS-00001.iso"));
        var invalidLines = new List<string>();
        int invalidCode = RunConversion(Settings(invalidIn, invalidOut, true, _ =>
            new LoadedCover { Bytes = Encoding.ASCII.GetBytes("not-an-image"), Format = "jpg", Width = 1, Height = 1 }),
            invalidLines);
        Require(invalidCode == 0, "invalid cover interrupted conversion");
        Require(invalidLines.Any(l => l.Contains("cover image is invalid", StringComparison.OrdinalIgnoreCase)),
            "invalid cover not logged");
        Require(Sha256(iso) == before, "source fixture changed");

        result["passed"] = true;
        result["detail"] = "cover sidecar: default off, JPEG/PNG exact same-base sidecars, no overwrite, "
            + "atomic temp cleanup, unavailable/invalid cover logged without interrupting conversion";
    }

    static void CustomProfiles(Dictionary<string, object> result, string outputPath)
    {
        var existing = new List<CustomConversionProfile>
        {
            new() { Id = EncoderProfiles.NewCustomId(), Name = "My Profile", Platform = "PS2", Media = "Auto",
                Version = "v5", CdCodecs = "cdzs", DvdCodecs = "zstd", CdHunk = 19584, DvdHunk = 4096 }
        };
        Require(EncoderProfiles.ValidateCustomProfileName("", existing).Length > 0, "empty name accepted");
        Require(EncoderProfiles.ValidateCustomProfileName(new string('x', 61), existing).Length > 0,
            "long name accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("bad/name", existing).Length > 0,
            "invalid chars accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("trailing.", existing).Length > 0,
            "trailing dot accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("my profile", existing).Length > 0,
            "duplicate name accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("PS2: Performance", existing).Length > 0,
            "built-in name accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("CON", existing).Length > 0,
            "reserved device name accepted");
        Require(EncoderProfiles.ValidateCustomProfileName("Valid Name", existing) == "",
            "valid name rejected");
        Require(EncoderProfiles.ValidateCustomProfileName("My Profile", existing, existing[0].Id) == "",
            "same id name update rejected");

        var invalidCodec = existing[0].Copy();
        invalidCodec.Id = EncoderProfiles.NewCustomId(); invalidCodec.Name = "Invalid Codec";
        invalidCodec.CdCodecs = "cdzs,bad";
        Require(EncoderProfiles.ValidateCustomProfile(invalidCodec).Length > 0, "invalid codec accepted");
        var invalidHunk = existing[0].Copy();
        invalidHunk.Id = EncoderProfiles.NewCustomId(); invalidHunk.Name = "Invalid Hunk";
        invalidHunk.CdHunk = 2449;
        Require(EncoderProfiles.ValidateCustomProfile(invalidHunk).Length > 0, "invalid hunk accepted");
        var ps1Dvd = existing[0].Copy();
        ps1Dvd.Id = EncoderProfiles.NewCustomId(); ps1Dvd.Name = "PS1 DVD";
        ps1Dvd.Platform = "PS1"; ps1Dvd.Media = "DVD";
        Require(EncoderProfiles.ValidateCustomProfile(ps1Dvd).Length > 0, "PS1 DVD accepted");
        var v4 = existing[0].Copy();
        v4.Id = EncoderProfiles.NewCustomId(); v4.Name = "Legacy Custom"; v4.Version = "v4";
        v4.CdCodecs = "bad"; v4.CdHunk = 9999;
        Require(EncoderProfiles.ValidateCustomProfile(v4).Length == 0, "valid v4 custom rejected");

        var settings = new EncoderSettings { Delete = true, SaveCover = true, ThreadsAuto = false, Threads = 1 };
        var custom = existing[0].Copy();
        custom.CdHunk = 4896; custom.CdCodecs = "cdlz"; custom.Media = "CD";
        EncoderProfiles.ApplyCustomProfile(settings, custom);
        Require(settings.Profile == custom.Id && settings.ProfileName == "My Profile"
            && settings.Delete && settings.SaveCover && !settings.ThreadsAuto && settings.Threads == 1,
            "custom profile changed independent settings");
        var eff = EncoderProfiles.Resolve(settings, MediaKind.CD);
        Require(eff.Kind == EncoderProfileKind.Custom && eff.ProfileId == custom.Id
            && eff.DisplayName == "My Profile" && eff.Hunk == 4896 && eff.Codecs == "cdlz"
            && eff.ChdVersion == 5 && eff.Verify, "custom resolve mismatch");
        var check = EncoderProfiles.CheckCompatibility(EncoderProfileKind.Custom,
            new List<QueueItem> { new() { System = "PS1", Media = "CD", Valid = true, Path = "a.iso" } }, settings);
        Require(check.Blocked, "custom media CD accepted PS1 item");
        // Deletion cannot be represented in a custom profile and is unaffected by selection.
        var deleteOff = new EncoderSettings { Delete = false };
        EncoderProfiles.ApplyCustomProfile(deleteOff, custom);
        Require(!deleteOff.Delete, "custom profile silently enabled deletion");
        var manualPreset = new EncoderSettings { ThreadsAuto = false, Threads = 1 };
        EncoderProfiles.ApplyPreset(manualPreset, EncoderProfileKind.Manual);
        Require(!manualPreset.ThreadsAuto && manualPreset.Threads == 1,
            "Manual preset overwrote Performance thread policy");

        var sanitized = EncoderProfiles.SanitizeCustomProfiles(new[]
        {
            existing[0], invalidCodec, invalidHunk, null,
            existing[0].Copy()
        });
        Require(sanitized.Count == 1 && sanitized[0].Id == existing[0].Id,
            "sanitize did not filter invalid/duplicate custom profiles");

        string dir = WorkDir(outputPath, "p15-custom-prefs");
        string path = Path.Combine(dir, "preferences.json");
        var prefs = new AppPreferences { CustomProfiles = new List<CustomConversionProfile> { custom }, DeleteOriginal = false };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        Require(existed && !migrated && error.Length == 0 && !loaded.DeleteOriginal,
            "custom preferences reload error");
        Require(loaded.CustomProfiles.Count == 1 && loaded.CustomProfiles[0].Name == "My Profile"
            && loaded.CustomProfiles[0].CdHunk == 4896 && loaded.CustomProfiles[0].Id == custom.Id,
            "custom profile persistence mismatch");
        Require(EncoderProfiles.Parse(loaded.CustomProfiles[0].Id) == EncoderProfileKind.Custom,
            "custom id parse failed");

        result["passed"] = true;
        result["detail"] = "custom profile name/param validation, security independence from delete/threads, "
            + "resolution, sanitize and preference persistence OK";
    }

    static void ChdmanSelection(Dictionary<string, object> result, string outputPath)
    {
        var zen3 = ChdmanSelector.CreateReferenceZen3();
        var intel = ChdmanSelector.CreateReferenceZen3();
        intel.Vendor = "GenuineIntel"; intel.Family = 0x6; intel.Model = 0x9E;
        intel.Features &= ~(CpuFeature.Sse4a | CpuFeature.Mwaitx | CpuFeature.Clzero | CpuFeature.Wbnoinvd);
        var noOsAvx = ChdmanSelector.CreateReferenceZen3();
        noOsAvx.OsAvxEnabled = false;

        Require(ChdmanSelector.NormalizePreference("amd") == ChdmanSelector.PreferenceAmdZen3
            && ChdmanSelector.NormalizePreference("generic") == ChdmanSelector.PreferenceGenericX64
            && ChdmanSelector.NormalizePreference("bogus") == ChdmanSelector.PreferenceAuto,
            "preference normalization mismatch");

        var autoAmd = ChdmanSelector.ResolveChdman(zen3, ChdmanSelector.PreferenceAuto,
            _ => new StartupProbeResult { Success = true });
        Require(autoAmd.Variant == ChdmanVariant.AmdZen3 && !autoAmd.FallbackUsed,
            "auto did not select AMD on compatible Zen 3");
        var forcedGeneric = ChdmanSelector.ResolveChdman(zen3, ChdmanSelector.PreferenceGenericX64,
            v => new StartupProbeResult { Success = v != ChdmanVariant.AmdZen3 });
        Require(forcedGeneric.Variant == ChdmanVariant.GenericX64
            && forcedGeneric.Reason.Contains("User selected generic x64", StringComparison.Ordinal),
            "user generic override not honored on compatible CPU");
        var forcedAmd = ChdmanSelector.ResolveChdman(zen3, ChdmanSelector.PreferenceAmdZen3,
            _ => new StartupProbeResult { Success = true });
        Require(forcedAmd.Variant == ChdmanVariant.AmdZen3
            && forcedAmd.Reason.Contains("User selected AMD Zen 3", StringComparison.Ordinal),
            "user AMD preference not honored");

        var intelAuto = ChdmanSelector.ResolveChdman(intel, ChdmanSelector.PreferenceAuto,
            _ => new StartupProbeResult { Success = true });
        Require(intelAuto.Variant == ChdmanVariant.GenericX64 && !intelAuto.FallbackUsed,
            "Intel did not get generic");
        Require(!ChdmanSelector.IsPreferenceAvailable(intel, ChdmanSelector.PreferenceAmdZen3),
            "AMD preference reported available on Intel");
        var intelAmd = ChdmanSelector.ResolveChdman(intel, ChdmanSelector.PreferenceAmdZen3,
            _ => new StartupProbeResult { Success = true });
        Require(intelAmd.Variant == ChdmanVariant.GenericX64 && intelAmd.FallbackUsed
            && intelAmd.Reason.Contains("not compatible", StringComparison.OrdinalIgnoreCase)
            && intelAmd.Reason.Contains("falling back safely", StringComparison.OrdinalIgnoreCase),
            "saved AMD preference did not safely fall back on incompatible CPU");
        var osAvxFallback = ChdmanSelector.ResolveChdman(noOsAvx, ChdmanSelector.PreferenceAmdZen3,
            _ => new StartupProbeResult { Success = true });
        Require(osAvxFallback.Variant == ChdmanVariant.GenericX64 && osAvxFallback.FallbackUsed
            && osAvxFallback.Reason.Contains("AVX", StringComparison.Ordinal),
            "OS AVX state check not preserved");
        var probeFallback = ChdmanSelector.ResolveChdman(zen3, ChdmanSelector.PreferenceAuto, variant =>
            variant == ChdmanVariant.AmdZen3
                ? new StartupProbeResult { Success = false, Detail = "simulated startup failure" }
                : new StartupProbeResult { Success = true });
        Require(probeFallback.Variant == ChdmanVariant.GenericX64 && probeFallback.FallbackUsed
            && probeFallback.FallbackDetail.Contains("simulated startup failure"),
            "AMD startup probe fallback mismatch");

        // Actual preference staging on this host; restore automatic afterwards.
        string dir = WorkDir(outputPath, "p15-chdman");
        string cache = Environment.GetEnvironmentVariable("CHDOPT_TEST_CACHE");
        if (string.IsNullOrWhiteSpace(cache))
            Environment.SetEnvironmentVariable("CHDOPT_TEST_CACHE", Path.Combine(dir, "cache"));
        BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceGenericX64 });
        bool actualGeneric = BundledTools.Selection != null
            && BundledTools.Selection.Variant == ChdmanVariant.GenericX64
            && BundledTools.Selection.Reason.Contains("User selected generic x64", StringComparison.Ordinal);
        BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceAuto });
        bool autoRestored = BundledTools.Selection != null
            && (ChdmanSelector.IsPreferenceAvailable(BundledTools.Cpu, ChdmanSelector.PreferenceAmdZen3)
                ? BundledTools.Selection.Variant == ChdmanVariant.AmdZen3
                : BundledTools.Selection.Variant == ChdmanVariant.GenericX64);
        Require(actualGeneric, "actual generic preference staging failed");
        Require(autoRestored, "actual automatic selection restore failed");
        // Invalid persisted/custom path must fail cleanly without stale Selection or null error.
        string missingTool = Path.Combine(dir, "missing", "chdman.exe");
        bool invalidRejected = false;
        try
        {
            BundledTools.Stage(new EncoderSettings { ChdmanPath = missingTool });
        }
        catch (Exception)
        {
            invalidRejected = true;
        }
        Require(invalidRejected && BundledTools.Selection == null
            && !string.IsNullOrEmpty(BundledTools.PreparationError),
            "invalid custom tool path left stale selection/error state");
        BundledTools.Stage(new EncoderSettings { ChdmanPreference = ChdmanSelector.PreferenceAuto });
        Require(BundledTools.Selection != null && BundledTools.PreparationError.Length == 0,
            "tool staging recovery after invalid custom path failed");

        result["passed"] = true;
        result["detail"] = "CHDman preference auto/AMD/generic, incompatible/OS-AVX/startup fallback, "
            + "persistence validation and actual staging selection OK";
    }

    static void ConfigurationLogTest(Dictionary<string, object> result)
    {
        var settings = new EncoderSettings
        {
            Input = @"C:\games", Output = @"C:\out", Online = true, Delete = true, SaveCover = true,
            ThreadsAuto = false, Threads = 2, ExtractionLimitMiB = 0, ChdmanPreference = ChdmanSelector.PreferenceAuto
        };
        EncoderProfiles.ApplyPreset(settings, EncoderProfileKind.Ps2Performance);
        settings.Delete = true; settings.SaveCover = true; settings.ThreadsAuto = false; settings.Threads = 2;
        long applied = ExtractionMemoryPolicy.AutoLimitBytes(MachineInfo.TotalPhysicalMemoryBytes);
        var selection = new ChdmanSelection
        {
            DisplayName = "Generic x64", FileName = ChdmanSelector.GenericFileName,
            Version = ChdmanSelector.MameVersion, Commit = ChdmanSelector.MameCommit
        };
        string global = ConfigurationLog.BuildGlobal(settings, applied, selection);
        foreach (string token in new[]
        {
            "Configuration:", "Profile: PS2: Performance", "CHDman: Generic x64 (chdman-x64.exe)",
            "MAME " + ChdmanSelector.MameVersion, "Threads: 2 (manual)", "Extraction memory: limit ",
            "Verification: enabled (mandatory)", "Pipeline: " + ConfigurationLog.PipelineStrategy,
            "Save covers: on", "Delete originals: on", "CD: createcd | CHD version: v5 | Codecs: cdzs | Hunk: 19584 bytes",
            "DVD: createdvd | CHD version: v5 | Codecs: zstd | Hunk: 4096 bytes"
        })
            Require(global.Contains(token, StringComparison.Ordinal), "global config missing: " + token);
        string cd = ConfigurationLog.BuildEntry(settings, "CD", "createcd", 5, "cdzs", 19584, false, applied, selection);
        string dvd = ConfigurationLog.BuildEntry(settings, "DVD", "createdvd", 5, "zstd", 4096, false, applied, selection);
        Require(cd.Contains("Media: CD") && cd.Contains("Command: createcd") && cd.Contains("Hunk: 19584 bytes"),
            "CD entry config missing");
        Require(dvd.Contains("Media: DVD") && dvd.Contains("Command: createdvd") && dvd.Contains("Hunk: 4096 bytes")
            && dvd.Contains("Codecs: zstd"), "DVD entry config missing");
        Require(cd != dvd, "CD/DVD effective config not distinct");
        Require(!global.Contains("http", StringComparison.OrdinalIgnoreCase)
            && !global.Contains("token", StringComparison.OrdinalIgnoreCase)
            && !global.Contains("password", StringComparison.OrdinalIgnoreCase),
            "sensitive data in config log");

        Localization.SetLanguage("pt-BR");
        try
        {
            string pt = MainWindow.TranslateReport(global);
            string ptEntry = MainWindow.TranslateReport("Entry configuration: " + cd);
            Require(pt.StartsWith("Configuração: ") && pt.Contains("Perfil: PS2: Performance")
                && pt.Contains("Mídia:") == false && pt.Contains("Verificação: ativada (obrigatória)")
                && pt.Contains("Memória de extração: limite ") && pt.Contains("Salvar capas: ligado")
                && pt.Contains("Excluir originais: ligado") && pt.Contains("Versão do CHD: v5")
                && !pt.Contains("Profile:") && !pt.Contains("Verification: enabled")
                && !pt.Contains("Save covers:"), "PT global config localization incomplete: " + pt);
            Require(ptEntry.StartsWith("Configuração da entrada: ")
                && ptEntry.Contains("Mídia: CD") && ptEntry.Contains("Comando: createcd")
                && !ptEntry.Contains("Media:"), "PT entry config localization incomplete: " + ptEntry);
            string ptCoverSaved = MainWindow.TranslateReport("Cover saved: game.jpg (Provider)");
            string ptCoverWarn = MainWindow.TranslateReport(
                "Warning: cover unavailable; cover file was not saved: game.chd");
            Require(ptCoverSaved.StartsWith("Capa salva: game.jpg")
                && ptCoverWarn.StartsWith("Aviso: capa indisponível; arquivo de capa não foi salvo: ")
                && !ptCoverWarn.Contains("cover file was not saved"),
                "PT cover sidecar log localization incomplete: " + ptCoverWarn);
        }
        finally { Localization.SetLanguage("en"); }
        result["passed"] = true;
        result["detail"] = "effective configuration log includes all fields, distinct CD/DVD entry config, "
            + "EN/PT complete translation, no duplicate/sensitive data";
    }

    static void AuditPaths(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p15-path-audit");
        string root = Path.Combine(dir, "root");
        Directory.CreateDirectory(root);
        foreach (string bad in new[]
        {
            "../outside.txt", "..\\outside.txt", "/absolute.txt", "C:\\absolute.txt", "sub/../../escape.iso",
            "CON", "nul.txt", "sub/COM1.iso", "AUX", "PRN", "LPT9.bin", "trailing.", "trailing ", "a//b.txt",
            "invalid<name>.txt", "colon:name.txt", "dot/./file.txt"
        })
        {
            bool rejected = false;
            try { FileSystemPaths.ResolveArchivePath(root, bad); }
            catch (IOException) { rejected = true; }
            Require(rejected, "unsafe archive path accepted: " + bad);
        }
        string safe = FileSystemPaths.ResolveArchivePath(root, "folder/MSX-00001.iso");
        Require(safe.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(safe) == "MSX-00001.iso", "safe archive path rejected");

        // Archive listing with reserved device entry is rejected before writing.
        string zipPath = Path.Combine(dir, "reserved.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("CON");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("reserved-device-entry");
        }
        string dest = Path.Combine(dir, "unpacked");
        Directory.CreateDirectory(dest);
        bool archiveRejected = false;
        try
        {
            var messages = new List<string>();
            var reader = new ArchiveReader(messages.Add);
            reader.ListAsync(zipPath, dest).GetAwaiter().GetResult();
        }
        catch (IOException) { archiveRejected = true; }
        Require(archiveRejected, "archive with reserved device entry was accepted");
        Require(!File.Exists(Path.Combine(dest, "CON")), "reserved archive path was written");

        result["passed"] = true;
        result["detail"] = "archive path traversal, reserved device names, trailing dots/spaces and invalid "
            + "characters rejected before writing; safe nested path accepted";
    }

    static void ViewerInfo(Dictionary<string, object> result)
    {
        var info = new GameInfo
        {
            Title = "Viewer Game", Serial = "SLUS-00001", OriginalSerial = "SLUS-00001",
            System = "PS1", Type = "CD", Region = "NTSC-U", Year = "1997", ReleaseDate = "1997-09-30",
            Developer = "Dev Studio", Publisher = "Pub", Languages = "English", Genre = "Action",
            Revision = "1.0", DiscNumber = "1", MetadataProvider = "PSX Data Center",
            MetadataConfidence = "exact", Status = "READY", CurrentFormat = "CHD v5",
            SourceFormat = "ISO", SourceSize = 1048576, CurrentSize = 524288,
            Source = "PRIVATE_SOURCE_PATH", CoverUrl = "https://private.invalid/cover"
        };
        var rows = CoverViewerInfo.BuildRows(info);
        var map = rows.ToDictionary(r => r.LabelKey, r => r.Value);
        foreach (string key in new[]
        {
            "Title", "Serial", "Platform", "Region", "Released", "Year", "Developer", "Publisher",
            "Languages", "Media type", "Revision", "Disc", "Genre", "Metadata source", "Confidence",
            "Status", "Current format", "Source format", "Original size", "CHD size"
        })
            Require(map.ContainsKey(key) && map[key].Length > 0, "viewer metadata missing " + key);
        string joined = string.Join("|", rows.SelectMany(r => new[] { r.LabelKey, r.Value }));
        Require(!joined.Contains("PRIVATE_SOURCE_PATH") && !joined.Contains("private.invalid"),
            "viewer exposed private path/URL");
        var enlarged = CoverViewerInfo.DisplaySize(800, 600);
        Require(enlarged.Width == 1600 && enlarged.Height == 1200 && enlarged.Scale == 2.0,
            "200% default display size not preserved");
        var proportional = CoverViewerInfo.DisplaySize(100, 80);
        Require(proportional.Width == 200 && proportional.Height == 160 && proportional.Scale == 2.0,
            "200% aspect ratio mismatch");
        var custom = CoverViewerInfo.DisplaySize(640, 480, 1.5);
        Require(custom.Width == 960 && custom.Height == 720 && custom.Scale == 1.5,
            "custom zoom mismatch");
        Require(CoverViewerInfo.GridColumns(900) == 3
            && CoverViewerInfo.GridColumns(600) == 3
            && CoverViewerInfo.GridColumns(420) == 2
            && CoverViewerInfo.GridColumns(260) == 1, "metadata grid column thresholds mismatch");
        result["passed"] = true;
        result["detail"] = "cover viewer metadata rows complete/private-free; 200% default preserves aspect; "
            + "multi-column threshold rules verified";
    }

    static void Preferences(Dictionary<string, object> result, string outputPath)
    {
        string dir = WorkDir(outputPath, "p15-prefs");
        string path = Path.Combine(dir, "preferences.json");
        var prefs = new AppPreferences
        {
            SaveCover = true, ChdmanPreference = "x64", ManualThreadsAuto = false, ManualThreads = 2,
            ExtractionLimitMiB = 64, DeleteOriginal = true,
            CustomProfiles = new List<CustomConversionProfile>
            {
                new() { Id = EncoderProfiles.NewCustomId(), Name = "Persisted Custom", Platform = "Auto",
                    Media = "CD", Version = "v5", CdCodecs = "cdlz,cdzs", DvdCodecs = "zstd",
                    CdHunk = 9792, DvdHunk = 4096 }
            }
        };
        AppPreferences.Save(path, prefs);
        var loaded = AppPreferences.LoadOrNew(path, out bool existed, out bool migrated, out string error);
        Require(existed && !migrated && error.Length == 0, "preferences reload error");
        Require(loaded.SaveCover && loaded.ChdmanPreference == "x64" && !loaded.ManualThreadsAuto
            && loaded.ManualThreads == 2 && loaded.ExtractionLimitMiB == 64 && loaded.DeleteOriginal,
            "new preferences round trip mismatch");
        Require(loaded.CustomProfiles.Count == 1 && loaded.CustomProfiles[0].Name == "Persisted Custom",
            "custom profiles not preserved");
        string legacyPath = Path.Combine(dir, "legacy.json");
        File.WriteAllText(legacyPath, "{\"Input\":\"C:\\\\games\",\"Online\":true}");
        var legacy = AppPreferences.LoadOrNew(legacyPath, out existed, out migrated, out error);
        Require(existed && migrated && !legacy.SaveCover && legacy.ChdmanPreference == "auto"
            && legacy.CustomProfiles != null && legacy.CustomProfiles.Count == 0 && !legacy.DeleteOriginal,
            "legacy defaults/migration mismatch for new preferences");
        result["passed"] = true;
        result["detail"] = "SaveCover/ChdmanPreference/performance/custom profiles persist; legacy migration "
            + "keeps safe defaults";
    }
}
