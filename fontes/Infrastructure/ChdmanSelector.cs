using System.Runtime.Intrinsics.X86;

[Flags]
enum CpuFeature : ulong
{
    None = 0,
    Sse3 = 1UL << 0,
    Pclmulqdq = 1UL << 1,
    Ssse3 = 1UL << 2,
    Fma = 1UL << 3,
    Cx16 = 1UL << 4,
    Sse41 = 1UL << 5,
    Sse42 = 1UL << 6,
    Movbe = 1UL << 7,
    Popcnt = 1UL << 8,
    Aes = 1UL << 9,
    Xsave = 1UL << 10,
    OsXsave = 1UL << 11,
    Avx = 1UL << 12,
    F16c = 1UL << 13,
    Rdrand = 1UL << 14,
    Fsgsbase = 1UL << 15,
    Bmi1 = 1UL << 16,
    Avx2 = 1UL << 17,
    Bmi2 = 1UL << 18,
    Rdseed = 1UL << 19,
    Adx = 1UL << 20,
    Clflushopt = 1UL << 21,
    Clwb = 1UL << 22,
    Sha = 1UL << 23,
    Pku = 1UL << 24,
    Vaes = 1UL << 25,
    Vpclmulqdq = 1UL << 26,
    Rdpid = 1UL << 27,
    LahfSahf = 1UL << 28,
    Abm = 1UL << 29,
    Sse4a = 1UL << 30,
    Prfchw = 1UL << 31,
    Mwaitx = 1UL << 32,
    Clzero = 1UL << 33,
    Wbnoinvd = 1UL << 34,
    Xsaveopt = 1UL << 35,
    Xsavec = 1UL << 36,
    Xsaves = 1UL << 37
}

sealed class CpuFacts
{
    public string Architecture { get; set; } = "Unknown";
    public string OsArchitecture { get; set; } = "Unknown";
    public string Vendor { get; set; } = "Unknown";
    public uint Family { get; set; }
    public uint Model { get; set; }
    public uint Stepping { get; set; }
    public string Brand { get; set; } = "";
    public CpuFeature Features { get; set; }
    public bool OsXsaveEnabled { get; set; }
    public bool OsAvxEnabled { get; set; }
    public bool OsAvx2Enabled { get; set; }
    public bool IsX64 => Architecture == "X64" && OsArchitecture == "X64";

    public string Describe() => $"{Vendor} family {Family} model {Model} stepping {Stepping}"
        + (String.IsNullOrWhiteSpace(Brand) ? "" : " — " + Brand);
}

sealed class CompatibilityResult
{
    public bool Compatible { get; set; }
    public bool IdentityVerified { get; set; }
    public List<string> MissingFeatures { get; set; } = new();
    public string Reason { get; set; } = "";
}

enum ChdmanVariant
{
    AmdZen3,
    GenericX64,
    Custom
}

sealed class ChdmanSelection
{
    public ChdmanVariant Variant { get; set; }
    public string FileName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool FallbackUsed { get; set; }
    public string FallbackDetail { get; set; } = "";
    public string Version { get; set; } = ChdmanSelector.MameVersion;
    public string Commit { get; set; } = ChdmanSelector.MameCommit;

    public string LogLine()
    {
        var text = new StringBuilder();
        text.Append("CHDman selection: ").Append(DisplayName).Append(" (").Append(FileName).Append(')')
            .Append(" | MAME ").Append(Version).Append(" | commit ").Append(Commit)
            .Append(" | reason: ").Append(Reason);
        if (FallbackUsed)
            text.Append(" | fallback: ").Append(FallbackDetail);
        return text.ToString();
    }
}

sealed class StartupProbeResult
{
    public bool Success { get; set; }
    public string Detail { get; set; } = "";
}

// Single testable module for CPU identification, safe bundled-tool selection,
// pre-conversion startup fallback, and the separately evaluated CHD v4 wrapper.
static class ChdmanSelector
{
    public const string MameVersion = "0.289";
    public const string MameCommit = "babdfe4c79c631064c0fa7c25fec135add75ad85";
    public const string AmdFileName = "chdman-amd-zen3.exe";
    public const string GenericFileName = "chdman-x64.exe";
    public const string CustomFileName = "chdman-custom.exe";
    public const string PreferenceAuto = "auto";
    public const string PreferenceAmdZen3 = "amd-zen3";
    public const string PreferenceGenericX64 = "x64";
    public const string PreferenceCustom = "custom";

    public static string NormalizePreference(string value)
    {
        string normalized = (value ?? "").Trim().ToLowerInvariant();
        return normalized switch
        {
            PreferenceAmdZen3 or "amd" or "zen3" or "amd-zen3-optimized" => PreferenceAmdZen3,
            PreferenceGenericX64 or "generic" or "generic-x64" or "x64-generic" => PreferenceGenericX64,
            _ => PreferenceAuto
        };
    }

    public static bool IsPreferenceAvailable(CpuFacts cpu, string preference)
    {
        string normalized = NormalizePreference(preference);
        if (normalized == PreferenceAmdZen3) return EvaluateZen3(cpu).Compatible;
        return normalized is PreferenceAuto or PreferenceGenericX64;
    }

    // Zen 3 family 25h models accepted as proven for the optimized binary.
    // Unknown family 25h models (for example uncertain Zen 3/4 variants) fall back safely.
    static readonly uint[] VerifiedZen3Models = { 0x01, 0x21, 0x40, 0x44, 0x50 };

    // GCC 16.2.0 `-march=znver3` instruction baseline (CPUID-observable), excluding PKU:
    // GCC defines __PKU__ for znver3, but no PKU instruction is emitted by these binaries
    // and AMD Ryzen 7 5700X CPUID reports PKU unsupported. Verified by objdump disassembly.
    public static readonly CpuFeature RequiredZen3Features =
        CpuFeature.Sse3 | CpuFeature.Pclmulqdq | CpuFeature.Ssse3 | CpuFeature.Fma |
        CpuFeature.Cx16 | CpuFeature.Sse41 | CpuFeature.Sse42 | CpuFeature.Movbe |
        CpuFeature.Popcnt | CpuFeature.Aes | CpuFeature.Xsave | CpuFeature.OsXsave |
        CpuFeature.Avx | CpuFeature.F16c | CpuFeature.Rdrand | CpuFeature.Fsgsbase |
        CpuFeature.Bmi1 | CpuFeature.Avx2 | CpuFeature.Bmi2 | CpuFeature.Rdseed |
        CpuFeature.Adx | CpuFeature.Clflushopt | CpuFeature.Clwb | CpuFeature.Sha |
        CpuFeature.Vaes | CpuFeature.Vpclmulqdq | CpuFeature.Rdpid | CpuFeature.LahfSahf |
        CpuFeature.Abm | CpuFeature.Sse4a | CpuFeature.Prfchw | CpuFeature.Mwaitx |
        CpuFeature.Clzero | CpuFeature.Wbnoinvd | CpuFeature.Xsaveopt | CpuFeature.Xsavec |
        CpuFeature.Xsaves;

    const uint PF_XSAVE_ENABLED = 17;
    const uint PF_AVX_INSTRUCTIONS_AVAILABLE = 39;
    const uint PF_AVX2_INSTRUCTIONS_AVAILABLE = 40;

    [DllImport("kernel32.dll")]
    static extern bool IsProcessorFeaturePresent(uint feature);

    public static CpuFacts CreateReferenceZen3()
    {
        return new CpuFacts
        {
            Architecture = "X64",
            OsArchitecture = "X64",
            Vendor = "AuthenticAMD",
            Family = 0x19,
            Model = 0x21,
            Stepping = 2,
            Brand = "Simulated AMD Ryzen 7 5700X",
            Features = RequiredZen3Features,
            OsXsaveEnabled = true,
            OsAvxEnabled = true,
            OsAvx2Enabled = true
        };
    }

    public static CpuFacts Detect()
    {
        var cpu = new CpuFacts
        {
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            OsArchitecture = RuntimeInformation.OSArchitecture.ToString()
        };
        if (!X86Base.IsSupported || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return cpu;

        try
        {
            var (leaf0a, leaf0b, leaf0c, leaf0d) = X86Base.CpuId(0, 0);
            byte[] vendorBytes =
            {
                (byte)leaf0b, (byte)(leaf0b >> 8), (byte)(leaf0b >> 16), (byte)(leaf0b >> 24),
                (byte)leaf0d, (byte)(leaf0d >> 8), (byte)(leaf0d >> 16), (byte)(leaf0d >> 24),
                (byte)leaf0c, (byte)(leaf0c >> 8), (byte)(leaf0c >> 16), (byte)(leaf0c >> 24)
            };
            cpu.Vendor = Encoding.ASCII.GetString(vendorBytes).TrimEnd('\0');
            uint maxBasic = (uint)leaf0a;
            if (maxBasic < 1) return cpu;

            var (a1, b1, c1, d1) = X86Base.CpuId(1, 0);
            uint eax1 = (uint)a1;
            uint baseFamily = (eax1 >> 8) & 0xF;
            uint extFamily = (eax1 >> 20) & 0xFF;
            uint baseModel = (eax1 >> 4) & 0xF;
            uint extModel = (eax1 >> 16) & 0xF;
            cpu.Family = baseFamily == 0xF ? baseFamily + extFamily : baseFamily;
            cpu.Model = (baseFamily == 0x6 || baseFamily == 0xF) ? (extModel << 4) | baseModel : baseModel;
            cpu.Stepping = eax1 & 0xF;

            uint ecx1 = (uint)c1;
            var features = CpuFeature.None;
            if ((ecx1 & (1u << 0)) != 0) features |= CpuFeature.Sse3;
            if ((ecx1 & (1u << 1)) != 0) features |= CpuFeature.Pclmulqdq;
            if ((ecx1 & (1u << 9)) != 0) features |= CpuFeature.Ssse3;
            if ((ecx1 & (1u << 12)) != 0) features |= CpuFeature.Fma;
            if ((ecx1 & (1u << 13)) != 0) features |= CpuFeature.Cx16;
            if ((ecx1 & (1u << 19)) != 0) features |= CpuFeature.Sse41;
            if ((ecx1 & (1u << 20)) != 0) features |= CpuFeature.Sse42;
            if ((ecx1 & (1u << 22)) != 0) features |= CpuFeature.Movbe;
            if ((ecx1 & (1u << 23)) != 0) features |= CpuFeature.Popcnt;
            if ((ecx1 & (1u << 25)) != 0) features |= CpuFeature.Aes;
            if ((ecx1 & (1u << 26)) != 0) features |= CpuFeature.Xsave;
            if ((ecx1 & (1u << 27)) != 0) features |= CpuFeature.OsXsave;
            if ((ecx1 & (1u << 28)) != 0) features |= CpuFeature.Avx;
            if ((ecx1 & (1u << 29)) != 0) features |= CpuFeature.F16c;
            if ((ecx1 & (1u << 30)) != 0) features |= CpuFeature.Rdrand;

            if (maxBasic >= 7)
            {
                var (_, b7, c7, _) = X86Base.CpuId(7, 0);
                uint ebx7 = (uint)b7;
                uint ecx7 = (uint)c7;
                if ((ebx7 & (1u << 0)) != 0) features |= CpuFeature.Fsgsbase;
                if ((ebx7 & (1u << 3)) != 0) features |= CpuFeature.Bmi1;
                if ((ebx7 & (1u << 5)) != 0) features |= CpuFeature.Avx2;
                if ((ebx7 & (1u << 8)) != 0) features |= CpuFeature.Bmi2;
                if ((ebx7 & (1u << 18)) != 0) features |= CpuFeature.Rdseed;
                if ((ebx7 & (1u << 19)) != 0) features |= CpuFeature.Adx;
                if ((ebx7 & (1u << 23)) != 0) features |= CpuFeature.Clflushopt;
                if ((ebx7 & (1u << 24)) != 0) features |= CpuFeature.Clwb;
                if ((ebx7 & (1u << 29)) != 0) features |= CpuFeature.Sha;
                if ((ecx7 & (1u << 3)) != 0) features |= CpuFeature.Pku;
                if ((ecx7 & (1u << 9)) != 0) features |= CpuFeature.Vaes;
                if ((ecx7 & (1u << 10)) != 0) features |= CpuFeature.Vpclmulqdq;
                if ((ecx7 & (1u << 22)) != 0) features |= CpuFeature.Rdpid;
            }

            var (ext0a, _, _, _) = X86Base.CpuId(unchecked((int)0x80000000), 0);
            uint maxExt = (uint)ext0a;
            if (maxExt >= 0x80000001)
            {
                var (_, _, cExt, _) = X86Base.CpuId(unchecked((int)0x80000001), 0);
                uint ecxExt = (uint)cExt;
                if ((ecxExt & (1u << 0)) != 0) features |= CpuFeature.LahfSahf;
                if ((ecxExt & (1u << 5)) != 0) features |= CpuFeature.Abm;
                if ((ecxExt & (1u << 6)) != 0) features |= CpuFeature.Sse4a;
                if ((ecxExt & (1u << 8)) != 0) features |= CpuFeature.Prfchw;
                if ((ecxExt & (1u << 29)) != 0) features |= CpuFeature.Mwaitx;
            }
            if (maxExt >= 0x80000008)
            {
                var (_, bExt8, _, _) = X86Base.CpuId(unchecked((int)0x80000008), 0);
                uint ebxExt8 = (uint)bExt8;
                if ((ebxExt8 & (1u << 0)) != 0) features |= CpuFeature.Clzero;
                if ((ebxExt8 & (1u << 9)) != 0) features |= CpuFeature.Wbnoinvd;
            }
            if (maxBasic >= 0xD && (features & CpuFeature.Xsave) != 0)
            {
                var (aD1, _, _, _) = X86Base.CpuId(0xD, 1);
                uint eaxD1 = (uint)aD1;
                if ((eaxD1 & (1u << 0)) != 0) features |= CpuFeature.Xsaveopt;
                if ((eaxD1 & (1u << 1)) != 0) features |= CpuFeature.Xsavec;
                if ((eaxD1 & (1u << 3)) != 0) features |= CpuFeature.Xsaves;
            }
            cpu.Features = features;

            if (maxExt >= 0x80000004)
            {
                byte[] brand = new byte[48];
                int pos = 0;
                int firstBrandLeaf = unchecked((int)0x80000002);
                int lastBrandLeaf = unchecked((int)0x80000004);
                for (int leaf = firstBrandLeaf; leaf <= lastBrandLeaf; leaf++)
                {
                    var (a, b, c, d) = X86Base.CpuId(leaf, 0);
                    foreach (int value in new[] { a, b, c, d })
                    {
                        BitConverter.TryWriteBytes(brand.AsSpan(pos, 4), value);
                        pos += 4;
                    }
                }
                cpu.Brand = Encoding.ASCII.GetString(brand).TrimEnd('\0', ' ');
            }

            try
            {
                cpu.OsXsaveEnabled = IsProcessorFeaturePresent(PF_XSAVE_ENABLED);
                cpu.OsAvxEnabled = IsProcessorFeaturePresent(PF_AVX_INSTRUCTIONS_AVAILABLE);
                cpu.OsAvx2Enabled = IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE);
            }
            catch (Exception)
            {
                cpu.OsXsaveEnabled = cpu.OsAvxEnabled = cpu.OsAvx2Enabled = false;
            }
        }
        catch (Exception)
        {
            // Any CPUID/OS probing failure keeps the safe unknown/generic defaults.
            cpu.Vendor = "Unknown";
            cpu.Features = CpuFeature.None;
        }
        return cpu;
    }

    public static List<string> MissingZen3Features(CpuFeature features)
    {
        var missing = RequiredZen3Features & ~features;
        var names = new List<string>();
        if (missing == CpuFeature.None) return names;
        foreach (CpuFeature feature in Enum.GetValues<CpuFeature>())
        {
            if (feature != CpuFeature.None && (missing & feature) != 0)
                names.Add(feature.ToString());
        }
        return names;
    }

    static bool OsAvxStateAvailable(CpuFacts cpu) =>
        cpu.OsXsaveEnabled && cpu.OsAvxEnabled && cpu.OsAvx2Enabled;

    public static CompatibilityResult EvaluateZen3(CpuFacts cpu)
    {
        var result = new CompatibilityResult();
        if (!cpu.IsX64)
        {
            result.Reason = $"Non-x64 architecture ({cpu.Architecture}/{cpu.OsArchitecture}); using generic x64 build";
            return result;
        }
        if (!String.Equals(cpu.Vendor, "AuthenticAMD", StringComparison.Ordinal))
        {
            result.Reason = String.Equals(cpu.Vendor, "GenuineIntel", StringComparison.Ordinal)
                ? "Intel CPU; using generic x64 build"
                : "Unknown CPU vendor '" + cpu.Vendor + "'; using generic x64 build";
            return result;
        }
        if (cpu.Family != 0x19 || Array.IndexOf(VerifiedZen3Models, cpu.Model) < 0)
        {
            result.Reason = $"AMD CPU family 0x{cpu.Family:X} model 0x{cpu.Model:X} is not a verified Zen 3 model; using generic x64 build";
            return result;
        }
        result.MissingFeatures = MissingZen3Features(cpu.Features);
        if (result.MissingFeatures.Count > 0)
        {
            result.Reason = "CPU is missing required Zen 3 instructions: "
                + String.Join(", ", result.MissingFeatures) + "; using generic x64 build";
            return result;
        }
        if (!OsAvxStateAvailable(cpu))
        {
            result.Reason = "Operating system does not enable required XSAVE/AVX/AVX2 state; using generic x64 build";
            return result;
        }
        result.Compatible = true;
        result.IdentityVerified = true;
        result.Reason = $"AMD Zen 3 ({cpu.Describe()}) verified with required znver3 instructions and OS AVX state";
        return result;
    }

    public static CompatibilityResult EvaluateChdV4(CpuFacts cpu)
    {
        var result = new CompatibilityResult();
        if (!cpu.IsX64)
        {
            result.Reason = "Bundled generic x64 CHD v4 wrapper requires x64 Windows";
            return result;
        }
        // P0.5 integrates the generic -march=x86-64 wrapper, so no Zen 3 or
        // AVX capability gate applies. CPUID detection stays centralized here.
        result.Compatible = true;
        result.IdentityVerified = true;
        result.Reason = $"Generic x64 CHD v4 wrapper integrated; compatible with Windows x64 ({cpu.Describe()})";
        return result;
    }

    public static ChdmanSelection SelectChdman(CpuFacts cpu) => SelectChdman(cpu, PreferenceAuto);

    public static ChdmanSelection SelectChdman(CpuFacts cpu, string preference)
    {
        string normalized = NormalizePreference(preference);
        var evaluation = EvaluateZen3(cpu);
        if (normalized == PreferenceGenericX64)
        {
            return new ChdmanSelection
            {
                Variant = ChdmanVariant.GenericX64,
                FileName = GenericFileName,
                DisplayName = "Generic x64",
                Reason = "User selected generic x64 build" + (evaluation.Compatible
                    ? " (AMD Zen 3 build available but not selected)" : "; " + evaluation.Reason)
            };
        }
        if (normalized == PreferenceAmdZen3 && evaluation.Compatible)
        {
            return new ChdmanSelection
            {
                Variant = ChdmanVariant.AmdZen3,
                FileName = AmdFileName,
                DisplayName = "AMD Zen 3",
                Reason = (normalized == PreferenceAmdZen3 ? "User selected AMD Zen 3 build; " : "")
                    + evaluation.Reason
            };
        }
        if (normalized == PreferenceAmdZen3 && !evaluation.Compatible)
        {
            return new ChdmanSelection
            {
                Variant = ChdmanVariant.GenericX64,
                FileName = GenericFileName,
                DisplayName = "Generic x64",
                Reason = "Saved AMD Zen 3 selection is not compatible on this CPU; falling back safely: "
                    + evaluation.Reason,
                FallbackUsed = true,
                FallbackDetail = "saved preference revalidated at startup"
            };
        }
        if (evaluation.Compatible)
        {
            return new ChdmanSelection
            {
                Variant = ChdmanVariant.AmdZen3,
                FileName = AmdFileName,
                DisplayName = "AMD Zen 3",
                Reason = evaluation.Reason
            };
        }
        return new ChdmanSelection
        {
            Variant = ChdmanVariant.GenericX64,
            FileName = GenericFileName,
            DisplayName = "Generic x64",
            Reason = evaluation.Reason
        };
    }

    public static ChdmanSelection SelectCustom(string path)
    {
        return new ChdmanSelection
        {
            Variant = ChdmanVariant.Custom,
            FileName = CustomFileName,
            DisplayName = "Custom override",
            Reason = "Custom chdman path configured: " + path,
            Version = "Custom",
            Commit = "Custom"
        };
    }

    public static ChdmanSelection ResolveChdman(CpuFacts cpu, Func<ChdmanVariant, StartupProbeResult> startupProbe) =>
        ResolveChdman(cpu, PreferenceAuto, startupProbe);

    public static ChdmanSelection ResolveChdman(CpuFacts cpu, string preference,
        Func<ChdmanVariant, StartupProbeResult> startupProbe)
    {
        var selected = SelectChdman(cpu, preference);
        if (selected.Variant == ChdmanVariant.AmdZen3)
        {
            StartupProbeResult probe;
            try
            {
                probe = startupProbe(ChdmanVariant.AmdZen3) ?? new StartupProbeResult { Success = false, Detail = "no probe result" };
            }
            catch (Exception ex)
            {
                probe = new StartupProbeResult { Success = false, Detail = ex.Message };
            }
            if (probe.Success) return selected;

            var fallback = new ChdmanSelection
            {
                Variant = ChdmanVariant.GenericX64,
                FileName = GenericFileName,
                DisplayName = "Generic x64",
                Reason = "AMD Zen 3 startup validation failed; " + selected.Reason + "; falling back to generic x64 build",
                FallbackUsed = true,
                FallbackDetail = String.IsNullOrWhiteSpace(probe.Detail) ? "startup probe failed" : probe.Detail
            };
            ValidateGenericStartup(fallback, startupProbe);
            return fallback;
        }

        ValidateGenericStartup(selected, startupProbe);
        return selected;
    }

    static void ValidateGenericStartup(ChdmanSelection selection, Func<ChdmanVariant, StartupProbeResult> startupProbe)
    {
        StartupProbeResult probe;
        try
        {
            probe = startupProbe(selection.Variant) ?? new StartupProbeResult { Success = false, Detail = "no probe result" };
        }
        catch (Exception ex)
        {
            probe = new StartupProbeResult { Success = false, Detail = ex.Message };
        }
        if (!probe.Success)
        {
            throw new IOException("Bundled " + selection.DisplayName + " binary failed startup validation: "
                + (String.IsNullOrWhiteSpace(probe.Detail) ? "startup probe failed" : probe.Detail));
        }
    }
}
