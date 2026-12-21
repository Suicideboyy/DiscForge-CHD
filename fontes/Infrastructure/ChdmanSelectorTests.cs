using System.Text.Json.Serialization;

sealed class CpuSnapshot
{
    [JsonPropertyName("architecture")] public string Architecture { get; set; } = "";
    [JsonPropertyName("os_architecture")] public string OsArchitecture { get; set; } = "";
    [JsonPropertyName("vendor")] public string Vendor { get; set; } = "";
    [JsonPropertyName("family")] public uint Family { get; set; }
    [JsonPropertyName("model")] public uint Model { get; set; }
    [JsonPropertyName("stepping")] public uint Stepping { get; set; }
    [JsonPropertyName("brand")] public string Brand { get; set; } = "";
    [JsonPropertyName("features")] public List<string> Features { get; set; } = new();
    [JsonPropertyName("missing_features")] public List<string> MissingFeatures { get; set; } = new();
    [JsonPropertyName("os_xsave")] public bool OsXsave { get; set; }
    [JsonPropertyName("os_avx")] public bool OsAvx { get; set; }
    [JsonPropertyName("os_avx2")] public bool OsAvx2 { get; set; }
    [JsonPropertyName("os_avx_state")] public bool OsAvxState => OsXsave && OsAvx && OsAvx2;

    public static CpuSnapshot From(CpuFacts cpu) => new()
    {
        Architecture = cpu.Architecture,
        OsArchitecture = cpu.OsArchitecture,
        Vendor = cpu.Vendor,
        Family = cpu.Family,
        Model = cpu.Model,
        Stepping = cpu.Stepping,
        Brand = cpu.Brand,
        Features = FeatureNames(cpu.Features),
        MissingFeatures = ChdmanSelector.MissingZen3Features(cpu.Features),
        OsXsave = cpu.OsXsaveEnabled,
        OsAvx = cpu.OsAvxEnabled,
        OsAvx2 = cpu.OsAvx2Enabled
    };

    public static List<string> FeatureNames(CpuFeature features)
    {
        var names = new List<string>();
        foreach (CpuFeature feature in Enum.GetValues<CpuFeature>())
            if (feature != CpuFeature.None && (features & feature) != 0)
                names.Add(feature.ToString());
        return names;
    }
}

sealed class ToolSelectionCase
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("cpu")] public CpuSnapshot Cpu { get; set; } = new();
    [JsonPropertyName("selected")] public string Selected { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("compatible")] public bool Compatible { get; set; }
    [JsonPropertyName("fallback_used")] public bool FallbackUsed { get; set; }
    [JsonPropertyName("fallback_detail")] public string FallbackDetail { get; set; } = "";
    [JsonPropertyName("v4_compatible")] public bool V4Compatible { get; set; }
    [JsonPropertyName("v4_reason")] public string V4Reason { get; set; } = "";
    [JsonPropertyName("error")] public string Error { get; set; } = "";
}

sealed class ToolSelectionActual
{
    [JsonPropertyName("cpu")] public CpuSnapshot Cpu { get; set; } = new();
    [JsonPropertyName("selected")] public string Selected { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("fallback_used")] public bool FallbackUsed { get; set; }
    [JsonPropertyName("fallback_detail")] public string FallbackDetail { get; set; } = "";
    [JsonPropertyName("v4_compatible")] public bool V4Compatible { get; set; }
    [JsonPropertyName("v4_reason")] public string V4Reason { get; set; } = "";
    [JsonPropertyName("executable")] public string Executable { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("commit")] public string Commit { get; set; } = "";
    [JsonPropertyName("staged_binaries_exist")] public bool StagedBinariesExist { get; set; }
    [JsonPropertyName("embedded_resources")] public List<string> EmbeddedResources { get; set; } = new();
}

sealed class ToolSelectionReport
{
    [JsonPropertyName("passed")] public bool Passed { get; set; }
    [JsonPropertyName("simulated")] public List<ToolSelectionCase> Simulated { get; set; } = new();
    [JsonPropertyName("actual")] public ToolSelectionActual Actual { get; set; } = new();
}

static class ChdmanSelectorTests
{
    static string VariantName(ChdmanVariant variant) => variant switch
    {
        ChdmanVariant.AmdZen3 => "AMD Zen 3",
        ChdmanVariant.GenericX64 => "Generic x64",
        ChdmanVariant.Custom => "Custom",
        _ => "Error"
    };

    static ToolSelectionCase Case(string name, CpuFacts cpu, bool expectCompatible, bool expectV4,
        bool expectFallback = false, bool expectStartupError = false, bool custom = false)
    {
        var evaluation = ChdmanSelector.EvaluateZen3(cpu);
        var v4 = ChdmanSelector.EvaluateChdV4(cpu);
        var result = new ToolSelectionCase
        {
            Name = name,
            Cpu = CpuSnapshot.From(cpu),
            Compatible = evaluation.Compatible,
            V4Compatible = v4.Compatible,
            V4Reason = v4.Reason
        };
        if (custom)
        {
            var customSelection = ChdmanSelector.SelectCustom("C:\\custom\\chdman.exe");
            result.Selected = VariantName(customSelection.Variant);
            result.Reason = customSelection.Reason;
            return result;
        }

        try
        {
            BundledTools.RequireChdV4Compatible(cpu);
            if (!expectV4) result.Error = "v4 guard allowed incompatible simulated CPU";
        }
        catch (PlatformNotSupportedException ex)
        {
            if (expectV4) result.Error = "v4 guard blocked compatible simulated CPU: " + ex.Message;
            else if (!ex.Message.Contains("x64")) result.Error = "v4 guard message lacked x64 requirement";
        }

        if (expectStartupError)
        {
            try
            {
                var selection = ChdmanSelector.ResolveChdman(cpu, _ => new StartupProbeResult { Success = false, Detail = "simulated startup failure" });
                result.Selected = VariantName(selection.Variant);
                result.Reason = selection.Reason;
                result.FallbackUsed = selection.FallbackUsed;
                result.Error = "expected startup failure was not raised";
            }
            catch (IOException ex)
            {
                result.Selected = "Error";
                result.Reason = ex.Message;
            }
            return result;
        }

        var calls = new List<ChdmanVariant>();
        var selectionResult = ChdmanSelector.ResolveChdman(cpu, variant =>
        {
            calls.Add(variant);
            if (expectFallback && variant == ChdmanVariant.AmdZen3)
                return new StartupProbeResult { Success = false, Detail = "simulated illegal instruction" };
            return new StartupProbeResult { Success = true, Detail = "simulated startup OK" };
        });
        result.Selected = VariantName(selectionResult.Variant);
        result.Reason = selectionResult.Reason;
        result.FallbackUsed = selectionResult.FallbackUsed;
        result.FallbackDetail = selectionResult.FallbackDetail;

        bool ok = evaluation.Compatible == expectCompatible
            && v4.Compatible == expectV4
            && selectionResult.FallbackUsed == expectFallback;
        if (expectFallback)
            ok &= selectionResult.Variant == ChdmanVariant.GenericX64
                && selectionResult.FallbackDetail.Contains("simulated illegal instruction");
        if (!ok)
            result.Error = "simulated expectation mismatch";
        return result;
    }

    public static int Run(string reportPath)
    {
        var simulated = new List<ToolSelectionCase>();

        var zen3 = ChdmanSelector.CreateReferenceZen3();
        simulated.Add(Case("amd_zen3_compatible", zen3, true, true));

        var zen2 = ChdmanSelector.CreateReferenceZen3();
        zen2.Family = 0x17;
        zen2.Model = 0x31;
        zen2.Brand = "Simulated AMD Zen 2";
        zen2.Features &= ~(CpuFeature.Vaes | CpuFeature.Vpclmulqdq | CpuFeature.Sha | CpuFeature.Clzero);
        simulated.Add(Case("amd_incompatible_family", zen2, false, true));

        var unknownModel = ChdmanSelector.CreateReferenceZen3();
        unknownModel.Model = 0x60;
        unknownModel.Brand = "Simulated AMD unverified family 25h model";
        simulated.Add(Case("amd_unverified_model_generic_chdman_wrapper_features_ok", unknownModel, false, true));

        var intel = ChdmanSelector.CreateReferenceZen3();
        intel.Vendor = "GenuineIntel";
        intel.Family = 0x6;
        intel.Model = 0x9E;
        intel.Brand = "Simulated Intel CPU";
        intel.Features &= ~(CpuFeature.Sse4a | CpuFeature.Mwaitx | CpuFeature.Clzero | CpuFeature.Wbnoinvd);
        simulated.Add(Case("intel_generic", intel, false, true));

        var unknownVendor = ChdmanSelector.CreateReferenceZen3();
        unknownVendor.Vendor = "UnknownVendor";
        unknownVendor.Brand = "Simulated unknown CPU";
        simulated.Add(Case("unknown_vendor_generic", unknownVendor, false, true));

        var missingAvx2 = ChdmanSelector.CreateReferenceZen3();
        missingAvx2.Features &= ~CpuFeature.Avx2;
        simulated.Add(Case("missing_avx2_generic", missingAvx2, false, true));

        var missingOs = ChdmanSelector.CreateReferenceZen3();
        missingOs.OsAvxEnabled = false;
        simulated.Add(Case("os_avx_state_disabled_generic", missingOs, false, true));

        var nonX64 = ChdmanSelector.CreateReferenceZen3();
        nonX64.Architecture = "Arm64";
        nonX64.OsArchitecture = "Arm64";
        simulated.Add(Case("non_x64_generic", nonX64, false, false));

        simulated.Add(Case("optimized_startup_failure_fallback", zen3, true, true, expectFallback: true));

        var genericFail = ChdmanSelector.CreateReferenceZen3();
        genericFail.Vendor = "GenuineIntel";
        genericFail.Family = 0x6;
        genericFail.Features &= ~(CpuFeature.Sse4a | CpuFeature.Mwaitx | CpuFeature.Clzero | CpuFeature.Wbnoinvd);
        simulated.Add(Case("generic_startup_failure_error", genericFail, false, true, expectStartupError: true));

        simulated.Add(Case("custom_override_preserved", zen3, true, true, custom: true));

        var actual = new ToolSelectionActual();
        bool passed = simulated.All(c => String.IsNullOrEmpty(c.Error));
        try
        {
            BundledTools.Stage();
            var cpu = BundledTools.Cpu;
            var selection = BundledTools.Selection;
            var v4 = ChdmanSelector.EvaluateChdV4(cpu);
            actual = new ToolSelectionActual
            {
                Cpu = CpuSnapshot.From(cpu),
                Selected = VariantName(selection.Variant),
                Reason = selection.Reason,
                FallbackUsed = selection.FallbackUsed,
                FallbackDetail = selection.FallbackDetail,
                V4Compatible = v4.Compatible,
                V4Reason = v4.Reason,
                Executable = selection.FileName,
                Version = selection.Version,
                Commit = selection.Commit,
                StagedBinariesExist = File.Exists(Path.Combine(BundledTools.Tools, ChdmanSelector.AmdFileName))
                    && File.Exists(Path.Combine(BundledTools.Tools, ChdmanSelector.GenericFileName))
                    && File.Exists(Path.Combine(BundledTools.Tools, BundledTools.V4ResourceName))
                    && !File.Exists(Path.Combine(BundledTools.Tools, "chdman.exe")),
                EmbeddedResources = Assembly.GetExecutingAssembly().GetManifestResourceNames().OrderBy(n => n).ToList()
            };
            passed &= actual.StagedBinariesExist;
        }
        catch (Exception ex)
        {
            actual.Selected = "Error";
            actual.Reason = ex.Message;
            passed = false;
        }

        var report = new ToolSelectionReport { Passed = passed, Simulated = simulated, Actual = actual };
        var options = new JsonSerializerOptions { WriteIndented = true };
        string output = JsonSerializer.Serialize(report, options);
        string directory = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(reportPath, output, new UTF8Encoding(false));
        return passed ? 0 : 1;
    }
}
