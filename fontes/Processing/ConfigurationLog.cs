/// <summary>Builds one canonical effective-configuration line for conversion
/// start and per-entry CD/DVD variations. Labels are localized by the UI log
/// renderer; no credentials, URLs or user paths are included here.</summary>
static class ConfigurationLog
{
    public const string PipelineStrategy = "sequential with controlled pre-extraction (depth 1)";

    static string ProfileName(EncoderSettings settings, MediaKind media = MediaKind.Unknown)
    {
        if (!string.IsNullOrWhiteSpace(settings.ProfileName)) return settings.ProfileName;
        var resolved = EncoderProfiles.Resolve(settings, media);
        return resolved.DisplayName;
    }

    static string ProfileId(EncoderSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.Profile)) return settings.Profile;
        return "manual";
    }

    static string ChdmanText(ChdmanSelection selection)
    {
        if (selection == null) return "Unavailable";
        return selection.DisplayName + " (" + selection.FileName + ") · MAME " + selection.Version
            + " (" + selection.Commit + ")";
    }

    static string ThreadText(EncoderSettings settings)
    {
        int threads = settings.ThreadsAuto
            ? Math.Max(1, MachineInfo.LogicalProcessors) : Math.Max(1, settings.Threads);
        return threads + " (" + (settings.ThreadsAuto ? "auto" : "manual") + ")";
    }

    static string MemoryText(long appliedLimit, int configuredMiB)
    {
        long mib = appliedLimit > 0 ? appliedLimit / ExtractionMemoryPolicy.MiB : 0;
        return "Extraction memory: limit " + mib + " MiB (" + (configuredMiB == 0 ? "auto" : "manual") + ")";
    }

    static string FormatText(EffectiveProfile profile)
    {
        string codecs = profile.UsesWrapper ? "DEFLATE (chd-v4 wrapper)" : profile.Codecs;
        string hunk = profile.UsesWrapper
            ? (profile.Command == "createcd" ? "9792" : "2048") + " bytes (fixed wrapper)"
            : profile.Hunk.ToString(CultureInfo.InvariantCulture) + " bytes";
        return profile.Command + " | CHD version: v" + profile.ChdVersion
            + " | Codecs: " + codecs + " | Hunk: " + hunk;
    }

    public static string BuildGlobal(EncoderSettings settings, long appliedLimit,
        ChdmanSelection selection)
    {
        var lines = new List<string>();
        lines.Add("Configuration: Profile: " + ProfileName(settings) + " (" + ProfileId(settings) + ")");
        lines.Add("CHDman: " + ChdmanText(selection));
        lines.Add("Threads: " + ThreadText(settings));
        lines.Add(MemoryText(appliedLimit, settings.ExtractionLimitMiB));
        lines.Add("Verification: enabled (mandatory)");
        lines.Add("Pipeline: " + PipelineStrategy);
        lines.Add("Save covers: " + (settings.SaveCover ? "on" : "off"));
        lines.Add("Delete originals: " + (settings.Delete ? "on" : "off"));
        if (EncoderProfiles.IsPs1Only(settings))
        {
            var resolved = EncoderProfiles.Resolve(settings, MediaKind.CD);
            lines.Add("CD: " + FormatText(resolved));
        }
        else
        {
            bool cdOnly = settings.MediaIsCdOnly();
            bool dvdOnly = settings.MediaIsDvdOnly();
            if (!dvdOnly)
            {
                var cd = EncoderProfiles.Resolve(settings, MediaKind.CD);
                lines.Add("CD: " + FormatText(cd));
            }
            if (!cdOnly)
            {
                var dvd = EncoderProfiles.Resolve(settings, MediaKind.DVD);
                lines.Add("DVD: " + FormatText(dvd));
            }
        }
        return string.Join(" | ", lines);
    }

    public static string BuildEntry(EncoderSettings settings, string media, string command, int chdVersion,
        string codecs, int hunk, bool usesWrapper, long appliedLimit, ChdmanSelection selection,
        string profileDisplayName = null)
    {
        string profile = string.IsNullOrWhiteSpace(profileDisplayName)
            ? ProfileName(settings, media == "DVD" ? MediaKind.DVD : MediaKind.CD) : profileDisplayName;
        var lines = new List<string>();
        lines.Add("Profile: " + profile + " (" + ProfileId(settings) + ")");
        lines.Add("Media: " + (string.IsNullOrWhiteSpace(media) ? "Unknown" : media));
        lines.Add("CHDman: " + ChdmanText(selection));
        lines.Add("Command: " + command);
        lines.Add("CHD version: v" + chdVersion);
        lines.Add("Codecs: " + (usesWrapper ? "DEFLATE (chd-v4 wrapper)" : codecs));
        lines.Add("Hunk: " + hunk.ToString(CultureInfo.InvariantCulture) + " bytes");
        lines.Add("Threads: " + ThreadText(settings));
        lines.Add(MemoryText(appliedLimit, settings.ExtractionLimitMiB));
        lines.Add("Verification: enabled (mandatory)");
        lines.Add("Pipeline: " + PipelineStrategy);
        lines.Add("Save covers: " + (settings.SaveCover ? "on" : "off"));
        lines.Add("Delete originals: " + (settings.Delete ? "on" : "off"));
        return string.Join(" | ", lines);
    }
}
