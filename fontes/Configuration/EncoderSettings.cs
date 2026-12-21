
class EncoderSettings
{
    public string Input;
    public string Output;
    public string Platform = "PS2";
    public bool AutoDetectSystem = false;
    public bool LegacyCompatibility = false;
    public string Cd = "cdlz,cdzs,cdzl,cdfl";
    public string Dvd = "lzma,zstd,zlib,flac";
    public int CdHunk = 2448;
    public int DvdHunk = 2048;
    public int Threads = MachineInfo.LogicalProcessors;
    public bool Delete = false;
    public bool Online = true;
    public string ChdmanPath = "";
    public string ChdmanPreference = ChdmanSelector.PreferenceAuto;
    public bool SaveCover = false;
    // P1.5: reads only an already-loaded session cover; never performs network access.
    public Func<GameInfo, LoadedCover> CoverProvider;
    // P1.0 additions: optional centralized profile identity, explicit queue,
    // media override and manual thread policy. Empty/legacy values keep the
    // prior command-line and folder behavior unchanged.
    public string Profile = "";
    public string ProfileName = "";
    public string ForceMedia = "";
    public bool ThreadsAuto = false;
    public List<string> QueueFiles = new();
    // P1.1: extraction dictionary memory limit in MiB; 0 = automatic (RAM-proportional).
    public int ExtractionLimitMiB;

    public void Validate()
    {
        QueueFiles ??= new List<string>();
        if (QueueFiles.Count > 0)
        {
            var normalized = new List<string>();
            foreach (string value in QueueFiles)
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new Exception("Invalid queued file path.");
                string full = Path.GetFullPath(value);
                if (!File.Exists(full))
                    throw new Exception("Queued file not found: " + Path.GetFileName(full));
                FileSystemPaths.EnsureNoLinks(full);
                if (!MediaFiles.IsDiscImage(full) && !MediaFiles.IsArchive(full))
                    throw new Exception("Unsupported queued file type: " + Path.GetFileName(full));
                if (!normalized.Contains(full, StringComparer.OrdinalIgnoreCase))
                    normalized.Add(full);
            }
            QueueFiles = normalized;
            if (string.IsNullOrWhiteSpace(Input))
                Input = Path.GetDirectoryName(QueueFiles[0]) ?? "";
        }

        Input = Path.GetFullPath(Input).TrimEnd('\\');
        Output = Path.GetFullPath(Output).TrimEnd('\\');
        if (!Directory.Exists(Input))
            throw new Exception("Select an existing input folder.");

        if (Input.Length < 3 || Output.Length < 3)
            throw new Exception("Select a folder, not a drive root.");

        if (Input.Equals(Output, StringComparison.OrdinalIgnoreCase) || Input.StartsWith(Output + "\\",
            StringComparison.OrdinalIgnoreCase))
            throw new Exception("Output must differ from input and must not contain the input folder.");

        string temp = Input + "\\temp";
        if (Output.Equals(temp, StringComparison.OrdinalIgnoreCase) || Output.StartsWith(temp + "\\",
            StringComparison.OrdinalIgnoreCase))
            throw new Exception("Output cannot be inside the input temporary folder.");

        FileSystemPaths.EnsureNoLinks(Input);
        FileSystemPaths.EnsureNoLinks(Output);

        if (Platform != "PS1" && Platform != "PS2")
            throw new Exception("Invalid platform.");

        if (ForceMedia != "" && ForceMedia != "CD" && ForceMedia != "DVD")
            throw new Exception("Invalid media selection.");

        if (!LegacyCompatibility)
        {
            if (Platform == "PS1" && ForceMedia == "DVD")
                throw new Exception("PS1 accepts only CD media.");
            // Same media requirements as ValidateManual/ValidateCustomProfile: a
            // profile restricted to CD or DVD must not validate the unused media.
            bool needsCd = AutoDetectSystem || Platform == "PS1"
                || ForceMedia == "CD" || ForceMedia.Length == 0;
            bool needsDvd = AutoDetectSystem || Platform == "PS2"
                || ForceMedia == "DVD" || ForceMedia.Length == 0;
            if (ForceMedia == "DVD") needsCd = false;
            if (ForceMedia == "CD") needsDvd = false;
            if (Platform == "PS1") needsDvd = false;
            if (needsCd)
            {
                CheckCodecs(Cd, new[] { "cdlz", "cdzs", "cdzl", "cdfl" }, "CD");
                if (CdHunk < 2448 || CdHunk > 1048576 || CdHunk % 2448 != 0)
                    throw new Exception("Invalid hunk size for the media.");
            }
            if (needsDvd)
            {
                CheckCodecs(Dvd, new[] { "lzma", "zstd", "zlib", "flac", "huff" }, "DVD");
                if (DvdHunk < 2048 || DvdHunk > 1048576 || DvdHunk % 2048 != 0)
                    throw new Exception("Invalid hunk size for the media.");
            }
        }

        string extractionError = ExtractionMemoryPolicy.ValidateManual(
            ExtractionLimitMiB, MachineInfo.TotalPhysicalMemoryBytes);
        if (extractionError.Length > 0)
            throw new Exception(extractionError);

        if (ThreadsAuto) Threads = Math.Max(1, MachineInfo.LogicalProcessors);
        if (Threads < 1 || Threads > MachineInfo.LogicalProcessors)
            throw new Exception("Invalid thread count.");
        BundledTools.ValidateSelectedTools(this);
        if (LegacyCompatibility)
            BundledTools.RequireChdV4Compatible();
    }

    static void CheckCodecs(string codecs, string[] allowed, string media)
    {
        if (string.IsNullOrWhiteSpace(codecs))
            throw new Exception($"Select at least one {media} codec in Encoding options.");
        string[] selected = codecs.Split(',');
        if (selected.Any(codec => !allowed.Contains(codec))
            || selected.Distinct().Count() != selected.Length)
            throw new Exception("Select valid codecs without duplicates.");
        if (selected.Length > 4)
            throw new Exception("Select up to four codecs per media type.");
    }
}
