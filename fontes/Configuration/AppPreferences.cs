/// <summary>Versioned, atomic application preferences (fresh install has no paths).</summary>
sealed class AppPreferences
{
    public int SchemaVersion { get; set; } = 2;
    public string Input { get; set; } = "";
    public string Output { get; set; } = "";
    public string ChdmanPath { get; set; } = "";
    public string Language { get; set; } = "en";
    public string Profile { get; set; } = "";
    public bool Online { get; set; } = true;
    // P1.2: automatic metadata lookup and on-demand online covers (session-only cache).
    public bool AutoIdentify { get; set; } = true;
    public bool LoadCovers { get; set; } = true;
    // P1.5: optional sidecar cover save next to the verified/promoted CHD (off by default).
    public bool SaveCover { get; set; }
    // P1.4: explicit file selection is persisted (paths) and restored when valid.
    public List<string> ExplicitFiles { get; set; } = new();
    // P1.5: user-defined compression profiles and CHDman preference; additive in schema 2.
    public List<CustomConversionProfile> CustomProfiles { get; set; } = new();
    public string ChdmanPreference { get; set; } = "auto";
    public bool DeleteOriginal { get; set; }
    public string ManualPlatform { get; set; } = "PS2";
    public string ManualMedia { get; set; } = "Auto";
    public string ManualVersion { get; set; } = "v5";
    public string ManualCdCodecs { get; set; } = "cdzs";
    public string ManualDvdCodecs { get; set; } = "zstd";
    public int ManualCdHunk { get; set; } = 19584;
    public int ManualDvdHunk { get; set; } = 4096;
    public bool ManualThreadsAuto { get; set; } = true;
    public int ManualThreads { get; set; } = Math.Max(1, MachineInfo.LogicalProcessors);
    public string LogFilter { get; set; } = "All";
    public bool LogAutoScroll { get; set; } = true;
    public double LogHeight { get; set; }
    // P1.1: extraction memory limit in MiB; 0 = automatic. Additive in schema 2.
    public int ExtractionLimitMiB { get; set; }
    // P1.6.1: expanded/collapsed state of compression options panel.
    public bool CompressionOptionsExpanded { get; set; } = true;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static AppPreferences LoadOrNew(string path, out bool existed, out bool migrated, out string error)
    {
        existed = File.Exists(path);
        migrated = false;
        error = "";
        if (!existed) return new AppPreferences();
        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            bool hasSchema = false;
            int loadedSchema = 0;
            if (root.TryGetProperty("SchemaVersion", out var schemaElement)
                && schemaElement.ValueKind == JsonValueKind.Number
                && schemaElement.TryGetInt32(out int parsedSchema))
            {
                hasSchema = true;
                loadedSchema = parsedSchema;
            }
            if (hasSchema && loadedSchema > 2)
            {
                string backup = path + ".unsupported-v" + loadedSchema + ".json";
                try
                {
                    if (!File.Exists(backup)) File.Copy(path, backup, false);
                }
                catch (Exception) { }
                error = "Preferences schema " + loadedSchema
                    + " is newer than supported schema 2; defaults used without overwriting the saved backup.";
                return new AppPreferences();
            }
            bool legacy = !hasSchema;
            var prefs = JsonSerializer.Deserialize<AppPreferences>(text, JsonOptions) ?? new AppPreferences();
            prefs.ExplicitFiles ??= new List<string>();
            prefs.CustomProfiles = prefs.CustomProfiles ?? new List<CustomConversionProfile>();
            prefs.ChdmanPreference = ChdmanSelector.NormalizePreference(prefs.ChdmanPreference);
            if (legacy)
            {
                migrated = true;
                string ReadString(string name) => root.TryGetProperty(name, out var p)
                    && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
                int ReadInt(string name) => root.TryGetProperty(name, out var p)
                    && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int number) ? number : 0;
                bool ReadBool(string name) => root.TryGetProperty(name, out var p)
                    && p.ValueKind == JsonValueKind.True;
                bool legacyCompat = ReadBool("LegacyCompatibility");
                bool autoDetect = ReadBool("AutoDetectSystem");
                string platform = ReadString("Platform");
                if (platform != "PS1" && platform != "PS2") platform = "PS2";
                prefs.Profile = EncoderProfiles.Id(EncoderProfiles.FromPlatformAndLegacy(platform, legacyCompat, autoDetect));
                prefs.ManualPlatform = autoDetect ? "Auto" : platform;
                string legacyCd = ReadString("Cd");
                string legacyDvd = ReadString("Dvd");
                if (!string.IsNullOrWhiteSpace(legacyCd)) prefs.ManualCdCodecs = legacyCd;
                if (!string.IsNullOrWhiteSpace(legacyDvd)) prefs.ManualDvdCodecs = legacyDvd;
                int legacyCdHunk = ReadInt("CdHunk");
                int legacyDvdHunk = ReadInt("DvdHunk");
                if (legacyCdHunk > 0) prefs.ManualCdHunk = legacyCdHunk;
                if (legacyDvdHunk > 0) prefs.ManualDvdHunk = legacyDvdHunk;
                int legacyThreads = ReadInt("Threads");
                if (legacyThreads > 0) prefs.ManualThreads = legacyThreads;
                if (root.TryGetProperty("ThreadsAuto", out var ta)
                    && ta.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    prefs.ManualThreadsAuto = ta.GetBoolean();
                if (root.TryGetProperty("Online", out var ol)
                    && ol.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    prefs.Online = ol.GetBoolean();
                if (ReadBool("DeleteOriginal") || ReadBool("Delete"))
                    prefs.DeleteOriginal = true;
                prefs.SchemaVersion = 2;
                if (string.IsNullOrWhiteSpace(prefs.Output) && !string.IsNullOrWhiteSpace(prefs.Input))
                    prefs.Output = Path.Combine(prefs.Input, "otimizados");
                if (string.IsNullOrWhiteSpace(prefs.ManualCdCodecs)) prefs.ManualCdCodecs = "cdzs";
                if (string.IsNullOrWhiteSpace(prefs.ManualDvdCodecs)) prefs.ManualDvdCodecs = "zstd";
                if (prefs.ManualCdHunk <= 0) prefs.ManualCdHunk = 19584;
                if (prefs.ManualDvdHunk <= 0) prefs.ManualDvdHunk = 4096;
            }
            prefs.SchemaVersion = 2;
            return prefs;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return new AppPreferences();
        }
    }

    public static void Save(string path, AppPreferences prefs)
    {
        prefs.SchemaVersion = 2;
        PreferencesStore.SaveAtomic(path, JsonSerializer.Serialize(prefs, JsonOptions));
    }

    public static List<string> MissingPaths(AppPreferences prefs)
    {
        var missing = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefs.Input) && !Directory.Exists(prefs.Input))
            missing.Add(prefs.Input);
        if (!string.IsNullOrWhiteSpace(prefs.Output) && !Directory.Exists(prefs.Output))
            missing.Add(prefs.Output);
        return missing;
    }
}
