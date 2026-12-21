enum EncoderProfileKind
{
    Ps1Performance,
    Ps1Smallest,
    Ps2Performance,
    Ps2Smallest,
    LegacyV4,
    Manual,
    Custom
}

enum MediaKind
{
    Unknown,
    CD,
    DVD
}

sealed class ProfileVariant
{
    public string Command = "";
    public int ChdVersion = 5;
    public string Codecs = "";
    public int Hunk;
    public bool UsesWrapper;

    public ProfileVariant Copy() => new()
    {
        Command = Command, ChdVersion = ChdVersion, Codecs = Codecs, Hunk = Hunk, UsesWrapper = UsesWrapper
    };
}

sealed class EncoderProfileDefinition
{
    public EncoderProfileKind Kind;
    public string Id = "";
    public string NameKey = "";
    public string DescriptionKey = "";
    public ProfileVariant Cd;
    public ProfileVariant Dvd;
    public bool ThreadsAuto = true;
    public bool Verify = true;
    public bool LegacyWarning => Kind == EncoderProfileKind.LegacyV4;
    public bool IsManual => Kind == EncoderProfileKind.Manual;
    public bool IsCustom => Kind == EncoderProfileKind.Custom;
}

sealed class EffectiveProfile
{
    public EncoderProfileKind Kind;
    public string ProfileId = "";
    public string NameKey = "";
    public string DisplayName = "";
    public string Command = "";
    public int ChdVersion = 5;
    public string Codecs = "";
    public int Hunk;
    public bool UsesWrapper;
    public bool ThreadsAuto = true;
    public int Threads;
    public bool Verify = true;
    public MediaKind Media = MediaKind.Unknown;
    public string ForceMedia = "";
    public bool Delete;
    public string EncoderCodecs => UsesWrapper ? "cdzl/zlib (internal) -> DEFLATE wrapper" : Codecs;
    public string VariantLabel => UsesWrapper ? "chd-v4 wrapper (DEFLATE)" : Codecs;
}

sealed class CompatibilityCheck
{
    public string Code = "";
    public string RecommendationId = "";
    public bool Blocked => Code.Length > 0;
}

/// <summary>
/// Single source of truth for the six conversion profiles requested by P1.0.
/// UI, command-line helpers, logs and tests all resolve through this catalog.
/// </summary>
static class EncoderProfiles
{
    public const string IdPs1Performance = "ps1-performance";
    public const string IdPs1Smallest = "ps1-smallest";
    public const string IdPs2Performance = "ps2-performance";
    public const string IdPs2Smallest = "ps2-smallest";
    public const string IdLegacyV4 = "legacy-v4";
    public const string IdManual = "manual";

    public static readonly IReadOnlyList<EncoderProfileDefinition> All = new[]
    {
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.Ps1Performance, Id = IdPs1Performance,
            NameKey = "PS1: Performance", DescriptionKey = "CD · cdzs · fastest · CHD v5 · modern emulators (zstd support)",
            Cd = new ProfileVariant { Command = "createcd", ChdVersion = 5, Codecs = "cdzs", Hunk = 19584 }
        },
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.Ps1Smallest, Id = IdPs1Smallest,
            NameKey = "PS1: Smallest size", DescriptionKey = "CD · 4 codecs · usually smaller, slower (content-dependent) · CHD v5 · wide modern compatibility",
            Cd = new ProfileVariant { Command = "createcd", ChdVersion = 5, Codecs = "cdlz,cdzs,cdzl,cdfl", Hunk = 19584 }
        },
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.Ps2Performance, Id = IdPs2Performance,
            NameKey = "PS2: Performance", DescriptionKey = "CD/DVD · zstd · fastest · CHD v5 · modern emulators (zstd support)",
            Cd = new ProfileVariant { Command = "createcd", ChdVersion = 5, Codecs = "cdzs", Hunk = 19584 },
            Dvd = new ProfileVariant { Command = "createdvd", ChdVersion = 5, Codecs = "zstd", Hunk = 4096 }
        },
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.Ps2Smallest, Id = IdPs2Smallest,
            NameKey = "PS2: Smallest size", DescriptionKey = "CD/DVD · 4 codecs · usually smaller, slower (content-dependent) · CHD v5 · wide modern compatibility",
            Cd = new ProfileVariant { Command = "createcd", ChdVersion = 5, Codecs = "cdlz,cdzs,cdzl,cdfl", Hunk = 19584 },
            Dvd = new ProfileVariant { Command = "createdvd", ChdVersion = 5, Codecs = "lzma,zstd,zlib,flac", Hunk = 4096 }
        },
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.LegacyV4, Id = IdLegacyV4,
            NameKey = "Legacy: CHD v4", DescriptionKey = "CD/DVD · DEFLATE wrapper · old devices · legacy readers",
            Cd = new ProfileVariant { Command = "createcd", ChdVersion = 4, Codecs = "cdzl", Hunk = 9792, UsesWrapper = true },
            Dvd = new ProfileVariant { Command = "createdvd", ChdVersion = 4, Codecs = "zlib", Hunk = 2048, UsesWrapper = true }
        },
        new EncoderProfileDefinition
        {
            Kind = EncoderProfileKind.Manual, Id = IdManual,
            NameKey = "Manual", DescriptionKey = "Choose platform, media, version and codecs"
        }
    };

    public static EncoderProfileDefinition Find(EncoderProfileKind kind)
    {
        if (kind == EncoderProfileKind.Custom)
        {
            return new EncoderProfileDefinition
            {
                Kind = EncoderProfileKind.Custom, Id = "custom",
                NameKey = "Custom profile", DescriptionKey = "User-defined conversion profile"
            };
        }
        return All.First(p => p.Kind == kind);
    }

    public static string Id(EncoderProfileKind kind) => Find(kind).Id;

    public static EncoderProfileKind? Parse(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        string value = id.Trim();
        if (value.StartsWith("custom:", StringComparison.OrdinalIgnoreCase))
            return EncoderProfileKind.Custom;
        foreach (var def in All)
            if (string.Equals(def.Id, value, StringComparison.OrdinalIgnoreCase))
                return def.Kind;
        return null;
    }

    public static string NewCustomId() => "custom:" + Guid.NewGuid().ToString("N");

    public static string ValidateCustomProfileName(string name, IEnumerable<CustomConversionProfile> existing,
        string ignoreId = null)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return "Enter a custom profile name.";
        if (trimmed.Length > 60) return "Custom profile name is too long (maximum 60 characters).";
        if (trimmed.Any(char.IsControl) || trimmed.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
            return "Custom profile name contains invalid characters.";
        if (trimmed.EndsWith('.') || trimmed.EndsWith(' '))
            return "Custom profile name cannot end with a dot or space.";
        if (Regex.IsMatch(trimmed, @"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return "Custom profile name is reserved.";
        foreach (var def in All)
        {
            string localized = Localization.T(def.NameKey);
            if (string.Equals(trimmed, def.NameKey, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, def.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, localized, StringComparison.OrdinalIgnoreCase))
                return "Custom profile name conflicts with a predefined profile.";
        }
        if (string.Equals(trimmed, "manual settings", StringComparison.OrdinalIgnoreCase))
            return "Custom profile name conflicts with a predefined profile.";
        foreach (var item in existing ?? Enumerable.Empty<CustomConversionProfile>())
        {
            if (item == null) continue;
            if (!string.IsNullOrEmpty(ignoreId)
                && string.Equals(item.Id, ignoreId, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals((item.Name ?? "").Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                return "A custom profile with this name already exists.";
        }
        return "";
    }

    public static string ValidateCustomProfile(CustomConversionProfile profile)
    {
        if (profile == null) return "Select a custom profile.";
        string nameError = ValidateCustomProfileName(profile.Name,
            new[] { profile }, profile.Id);
        if (nameError.Length > 0) return nameError;
        return ValidateCustomProfileParameters(profile);
    }

    public static void ApplyCustomProfile(EncoderSettings settings, CustomConversionProfile profile)
    {
        if (settings == null || profile == null) return;
        settings.Profile = string.IsNullOrWhiteSpace(profile.Id) ? NewCustomId() : profile.Id;
        settings.ProfileName = (profile.Name ?? "").Trim();
        settings.AutoDetectSystem = profile.Platform == "Auto";
        settings.Platform = profile.Platform == "PS1" ? "PS1" : "PS2";
        settings.ForceMedia = profile.Media is "CD" or "DVD" ? profile.Media : "";
        settings.LegacyCompatibility = profile.Version == "v4";
        settings.Cd = profile.CdCodecs;
        settings.Dvd = profile.DvdCodecs;
        settings.CdHunk = profile.CdHunk;
        settings.DvdHunk = profile.DvdHunk;
    }

    public static CustomConversionProfile CaptureCustomProfile(string id, string name, EncoderSettings settings)
    {
        return new CustomConversionProfile
        {
            Id = string.IsNullOrWhiteSpace(id) ? NewCustomId() : id,
            Name = (name ?? "").Trim(),
            Platform = settings.AutoDetectSystem ? "Auto" : settings.Platform == "PS1" ? "PS1" : "PS2",
            Media = settings.ForceMedia is "CD" or "DVD" ? settings.ForceMedia : "Auto",
            Version = settings.LegacyCompatibility ? "v4" : "v5",
            CdCodecs = settings.Cd ?? "cdzs",
            DvdCodecs = settings.Dvd ?? "zstd",
            CdHunk = settings.CdHunk,
            DvdHunk = settings.DvdHunk
        };
    }

    public static List<CustomConversionProfile> SanitizeCustomProfiles(IEnumerable<CustomConversionProfile> source)
    {
        var result = new List<CustomConversionProfile>();
        if (source == null) return result;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in source)
        {
            if (raw == null) continue;
            var item = raw.Copy();
            item.Name = (item.Name ?? "").Trim();
            item.Platform = item.Platform is "Auto" or "PS1" or "PS2" ? item.Platform : "PS2";
            item.Media = item.Media is "Auto" or "CD" or "DVD" ? item.Media : "Auto";
            item.Version = item.Version == "v4" ? "v4" : "v5";
            if (string.IsNullOrWhiteSpace(item.Id)
                || !item.Id.StartsWith("custom:", StringComparison.OrdinalIgnoreCase)
                || item.Id.Length > 80 || item.Id.Skip(7).Any(c => !Uri.IsHexDigit(c)))
                item.Id = NewCustomId();
            if (ids.Contains(item.Id)) item.Id = NewCustomId();
            string nameError = ValidateCustomProfileName(item.Name, new[] { item }, item.Id);
            if (nameError.Length > 0 || names.Contains(item.Name)) continue;
            string paramsError = ValidateCustomProfileParameters(item);
            if (paramsError.Length > 0) continue;
            ids.Add(item.Id);
            names.Add(item.Name);
            result.Add(item);
        }
        return result;
    }

    static string ValidateCustomProfileParameters(CustomConversionProfile profile)
    {
        if (profile.Platform is not ("Auto" or "PS1" or "PS2")) return "Invalid platform.";
        if (profile.Media is not ("Auto" or "CD" or "DVD")) return "Invalid media selection.";
        if (profile.Platform == "PS1" && profile.Media == "DVD") return "PS1 accepts only CD media.";
        if (profile.Version is not ("v4" or "v5")) return "Invalid CHD version.";
        if (profile.Version == "v4") return "";
        bool needsDvd = profile.Platform != "PS1" && profile.Media != "CD";
        bool needsCd = profile.Media != "DVD" && (profile.Platform != "PS1" || profile.Media != "DVD");
        if (profile.Platform == "PS1") needsCd = true;
        if (profile.Media == "CD") { needsCd = true; needsDvd = false; }
        if (profile.Media == "DVD") { needsCd = false; needsDvd = profile.Platform != "PS1"; }
        if (profile.Platform == "PS2" && profile.Media == "Auto") { needsCd = true; needsDvd = true; }
        if (needsCd)
        {
            string cd = ValidateCodecList(profile.CdCodecs, MediaKind.CD);
            if (cd.Length > 0) return cd;
            string hunk = ValidateHunk(profile.CdHunk, MediaKind.CD);
            if (hunk.Length > 0) return hunk;
        }
        if (needsDvd)
        {
            string dvd = ValidateCodecList(profile.DvdCodecs, MediaKind.DVD);
            if (dvd.Length > 0) return dvd;
            string hunk = ValidateHunk(profile.DvdHunk, MediaKind.DVD);
            if (hunk.Length > 0) return hunk;
        }
        return "";
    }

    public static EncoderProfileKind FromPlatformAndLegacy(string platform, bool legacy, bool autoDetect)
    {
        if (legacy) return EncoderProfileKind.LegacyV4;
        if (autoDetect) return EncoderProfileKind.Manual;
        return string.Equals(platform, "PS1", StringComparison.OrdinalIgnoreCase)
            ? EncoderProfileKind.Ps1Performance : EncoderProfileKind.Ps2Performance;
    }

    public static ProfileVariant VariantFor(EncoderProfileKind kind, MediaKind media)
    {
        var def = Find(kind);
        if (def.IsManual) return null;
        return media == MediaKind.DVD ? def.Dvd : def.Cd;
    }

    /// <summary>Applies a preset to the existing engine settings contract.</summary>
    public static void ApplyPreset(EncoderSettings settings, EncoderProfileKind kind)
    {
        var def = Find(kind);
        settings.Profile = def.Id;
        settings.ProfileName = Localization.T(def.NameKey);
        if (kind == EncoderProfileKind.Manual)
            return;

        bool ps1 = kind is EncoderProfileKind.Ps1Performance or EncoderProfileKind.Ps1Smallest;
        settings.Platform = ps1 ? "PS1" : "PS2";
        settings.AutoDetectSystem = kind == EncoderProfileKind.LegacyV4;
        settings.LegacyCompatibility = kind == EncoderProfileKind.LegacyV4;
        settings.ForceMedia = "";
        settings.Cd = def.Cd?.Codecs ?? "cdzs";
        settings.CdHunk = def.Cd?.Hunk ?? 19584;
        settings.Dvd = def.Dvd?.Codecs ?? "zstd";
        settings.DvdHunk = def.Dvd?.Hunk ?? 4096;
        // Threads are owned solely by Settings > Performance after P1.5.
    }

    public static EffectiveProfile ResolvePreview(EncoderProfileKind kind, MediaKind media, int? threads = null)
    {
        var settings = new EncoderSettings
        {
            Profile = Id(kind),
            ThreadsAuto = true,
            Threads = Math.Max(1, MachineInfo.LogicalProcessors)
        };
        if (kind == EncoderProfileKind.Manual)
        {
            settings.Platform = "PS2";
            settings.AutoDetectSystem = true;
            settings.Cd = "cdzs";
            settings.CdHunk = 19584;
            settings.Dvd = "zstd";
            settings.DvdHunk = 4096;
            settings.ThreadsAuto = true;
        }
        else
        {
            ApplyPreset(settings, kind);
        }
        if (threads.HasValue)
        {
            settings.Threads = Math.Max(1, threads.Value);
            settings.ThreadsAuto = threads.Value == Math.Max(1, MachineInfo.LogicalProcessors);
        }
        return Resolve(settings, media);
    }

    public static EffectiveProfile Resolve(EncoderSettings settings, MediaKind media)
    {
        var kind = Parse(settings.Profile) ?? EncoderProfileKind.Manual;
        var def = Find(kind);
        var result = new EffectiveProfile
        {
            Kind = kind, ProfileId = def.Id, NameKey = def.NameKey,
            DisplayName = kind == EncoderProfileKind.Custom && !string.IsNullOrWhiteSpace(settings.ProfileName)
                ? settings.ProfileName : Localization.T(def.NameKey),
            Verify = true, Delete = settings.Delete,
            ThreadsAuto = settings.ThreadsAuto,
            Threads = Math.Max(1, settings.Threads),
            Media = media
        };
        if (settings.ThreadsAuto) result.Threads = Math.Max(1, MachineInfo.LogicalProcessors);

        if (kind == EncoderProfileKind.Manual || kind == EncoderProfileKind.Custom)
        {
            if (kind == EncoderProfileKind.Custom)
                result.ProfileId = string.IsNullOrWhiteSpace(settings.Profile)
                    ? "custom" : settings.Profile;
            string forced = settings.ForceMedia ?? "";
            MediaKind effectiveMedia = media != MediaKind.Unknown ? media
                : forced == "DVD" ? MediaKind.DVD
                : forced == "CD" ? MediaKind.CD : MediaKind.Unknown;
            result.Media = effectiveMedia;
            bool legacy = settings.LegacyCompatibility;
            bool dvd = effectiveMedia == MediaKind.DVD;
            result.Command = dvd ? "createdvd" : "createcd";
            result.ChdVersion = legacy ? 4 : 5;
            result.UsesWrapper = legacy;
            result.Codecs = legacy ? (dvd ? "zlib" : "cdzl") : (dvd ? settings.Dvd : settings.Cd);
            result.Hunk = legacy ? (dvd ? 2048 : 9792) : (dvd ? settings.DvdHunk : settings.CdHunk);
            result.ForceMedia = forced;
            result.Threads = settings.ThreadsAuto
                ? Math.Max(1, MachineInfo.LogicalProcessors) : Math.Max(1, settings.Threads);
            return result;
        }

        result.ThreadsAuto = settings.ThreadsAuto;
        result.Threads = settings.ThreadsAuto
            ? Math.Max(1, MachineInfo.LogicalProcessors) : Math.Max(1, settings.Threads);
        result.UsesWrapper = def.LegacyWarning;
        MediaKind resolvedMedia = media;
        if (resolvedMedia == MediaKind.Unknown)
            resolvedMedia = def.Dvd != null ? MediaKind.DVD : MediaKind.CD;
        var variant = resolvedMedia == MediaKind.DVD ? def.Dvd : def.Cd;
        if (variant == null)
        {
            // PS2 profiles accept both media; unknown previews the applicable CD variant.
            variant = def.Cd ?? def.Dvd;
            resolvedMedia = variant == def.Cd ? MediaKind.CD : MediaKind.DVD;
        }
        result.Media = resolvedMedia;
        result.Command = variant.Command;
        result.ChdVersion = variant.ChdVersion;
        result.Codecs = variant.Codecs;
        result.Hunk = variant.Hunk;
        result.UsesWrapper = variant.UsesWrapper;
        return result;
    }

    public static void SetManualSettings(EncoderSettings settings, string platform, string media,
        string version, string cdCodecs, string dvdCodecs, int cdHunk, int dvdHunk,
        bool threadsAuto, int threads, int threadLimit)
    {
        bool auto = string.Equals(platform, "Auto", StringComparison.OrdinalIgnoreCase);
        settings.Profile = IdManual;
        settings.ProfileName = Localization.T("Manual");
        settings.AutoDetectSystem = auto;
        settings.Platform = string.Equals(platform, "PS1", StringComparison.OrdinalIgnoreCase) ? "PS1" : "PS2";
        settings.ForceMedia = string.Equals(media, "CD", StringComparison.OrdinalIgnoreCase) ? "CD"
            : string.Equals(media, "DVD", StringComparison.OrdinalIgnoreCase) ? "DVD" : "";
        settings.LegacyCompatibility = string.Equals(version, "v4", StringComparison.OrdinalIgnoreCase)
            || string.Equals(version, "4", StringComparison.OrdinalIgnoreCase);
        settings.Cd = cdCodecs;
        settings.Dvd = dvdCodecs;
        settings.CdHunk = cdHunk;
        settings.DvdHunk = dvdHunk;
        settings.ThreadsAuto = threadsAuto;
        int logical = Math.Max(1, MachineInfo.LogicalProcessors);
        int limit = Math.Clamp(threadLimit <= 0 ? logical : threadLimit, 1, logical);
        settings.Threads = threadsAuto ? logical : Math.Clamp(threads, 1, limit);
    }

    public static (bool Ok, string Detail) CatalogAudit()
    {
        if (All.Count != 6) return (false, "profile count != 6");
        if (All.Select(p => p.Id).Distinct().Count() != 6) return (false, "duplicate profile id");
        var ids = new HashSet<string>(All.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        foreach (string expected in new[]
        {
            IdPs1Performance, IdPs1Smallest, IdPs2Performance, IdPs2Smallest, IdLegacyV4, IdManual
        })
            if (!ids.Contains(expected)) return (false, "missing profile " + expected);

        EffectiveProfile P(EncoderProfileKind kind, MediaKind media) =>
            ResolvePreview(kind, media);
        var p1 = P(EncoderProfileKind.Ps1Performance, MediaKind.CD);
        if (p1.Command != "createcd" || p1.ChdVersion != 5 || p1.Codecs != "cdzs" || p1.Hunk != 19584
            || !p1.ThreadsAuto || !p1.Verify) return (false, "PS1 performance mismatch");
        if (Find(EncoderProfileKind.Ps1Performance).Dvd != null) return (false, "PS1 profile exposed DVD");
        var p2 = P(EncoderProfileKind.Ps1Smallest, MediaKind.CD);
        if (p2.Command != "createcd" || p2.ChdVersion != 5 || p2.Codecs != "cdlz,cdzs,cdzl,cdfl"
            || p2.Hunk != 19584 || !p2.ThreadsAuto || !p2.Verify) return (false, "PS1 smallest mismatch");
        var p3dvd = P(EncoderProfileKind.Ps2Performance, MediaKind.DVD);
        var p3cd = P(EncoderProfileKind.Ps2Performance, MediaKind.CD);
        if (p3dvd.Command != "createdvd" || p3dvd.ChdVersion != 5 || p3dvd.Codecs != "zstd" || p3dvd.Hunk != 4096
            || p3cd.Command != "createcd" || p3cd.Codecs != "cdzs" || p3cd.Hunk != 19584
            || !p3dvd.ThreadsAuto || !p3dvd.Verify) return (false, "PS2 performance mismatch");
        var p4dvd = P(EncoderProfileKind.Ps2Smallest, MediaKind.DVD);
        var p4cd = P(EncoderProfileKind.Ps2Smallest, MediaKind.CD);
        if (p4dvd.Command != "createdvd" || p4dvd.ChdVersion != 5
            || p4dvd.Codecs != "lzma,zstd,zlib,flac" || p4dvd.Hunk != 4096
            || p4cd.Command != "createcd" || p4cd.Codecs != "cdlz,cdzs,cdzl,cdfl" || p4cd.Hunk != 19584
            || !p4dvd.ThreadsAuto || !p4dvd.Verify) return (false, "PS2 smallest mismatch");
        var p5cd = P(EncoderProfileKind.LegacyV4, MediaKind.CD);
        var p5dvd = P(EncoderProfileKind.LegacyV4, MediaKind.DVD);
        if (p5cd.ChdVersion != 4 || !p5cd.UsesWrapper || p5cd.Hunk != 9792
            || p5dvd.ChdVersion != 4 || !p5dvd.UsesWrapper || p5dvd.Hunk != 2048
            || !p5cd.Verify || !p5dvd.Verify || !Find(EncoderProfileKind.LegacyV4).LegacyWarning)
            return (false, "legacy mismatch");
        var manual = Find(EncoderProfileKind.Manual);
        if (!manual.IsManual || manual.Cd != null || manual.Dvd != null) return (false, "manual mismatch");
        return (true, "6 profiles exact");
    }

    public static string ValidateCodecList(string codecs, MediaKind media)
    {
        string[] allowed = media == MediaKind.DVD
            ? new[] { "lzma", "zstd", "zlib", "flac", "huff" }
            : new[] { "cdlz", "cdzs", "cdzl", "cdfl" };
        if (string.IsNullOrWhiteSpace(codecs)) return media == MediaKind.DVD
            ? "Select at least one DVD codec." : "Select at least one CD codec.";
        string[] selected = codecs.Split(',');
        if (selected.Any(c => !allowed.Contains(c)) || selected.Distinct().Count() != selected.Length)
            return "Select valid codecs without duplicates.";
        if (selected.Length > 4) return "Select up to four codecs per media type.";
        return "";
    }

    public static string ValidateHunk(int hunk, MediaKind media)
    {
        int unit = media == MediaKind.DVD ? 2048 : 2448;
        if (hunk < unit || hunk > 1048576 || hunk % unit != 0)
            return "Invalid hunk size for the media.";
        return "";
    }

    public static string ValidateManual(EncoderSettings settings)
    {
        if (settings.Platform != "PS1" && settings.Platform != "PS2") return "Invalid platform.";
        if (settings.ForceMedia is not ("" or "CD" or "DVD")) return "Invalid media selection.";
        if (settings.Platform == "PS1" && settings.ForceMedia == "DVD")
            return "PS1 accepts only CD media.";
        if (settings.ThreadsAuto)
        {
            settings.Threads = Math.Max(1, MachineInfo.LogicalProcessors);
        }
        else if (settings.Threads < 1 || settings.Threads > Math.Max(1, MachineInfo.LogicalProcessors))
        {
            return "Invalid thread count.";
        }
        if (settings.LegacyCompatibility) return ""; // v4 wrapper is fixed DEFLATE + 9792/2048.
        bool needsCd = settings.AutoDetectSystem || settings.Platform == "PS1"
            || settings.ForceMedia == "CD" || settings.ForceMedia.Length == 0;
        bool needsDvd = settings.AutoDetectSystem || settings.Platform == "PS2"
            || settings.ForceMedia == "DVD" || settings.ForceMedia.Length == 0;
        if (settings.ForceMedia == "DVD") needsCd = false;
        if (settings.ForceMedia == "CD") needsDvd = false;
        if (settings.Platform == "PS1") needsDvd = false;
        if (needsCd)
        {
            string cd = ValidateCodecList(settings.Cd, MediaKind.CD);
            if (cd.Length > 0) return cd;
            string hunk = ValidateHunk(settings.CdHunk, MediaKind.CD);
            if (hunk.Length > 0) return hunk;
        }
        if (needsDvd)
        {
            string dvd = ValidateCodecList(settings.Dvd, MediaKind.DVD);
            if (dvd.Length > 0) return dvd;
            string hunk = ValidateHunk(settings.DvdHunk, MediaKind.DVD);
            if (hunk.Length > 0) return hunk;
        }
        return "";
    }

    public static CompatibilityCheck CheckCompatibility(EncoderProfileKind kind, IReadOnlyList<QueueItem> items,
        EncoderSettings manual = null)
    {
        bool hasPs1 = items.Any(i => i.System == "PS1");
        bool hasPs2 = items.Any(i => i.System == "PS2");
        bool hasCd = items.Any(i => i.Media == "CD");
        bool hasDvd = items.Any(i => i.Media == "DVD");
        bool hasFixedCd = items.Any(i => i.Media == "CD" && !i.MediaAmbiguous);
        bool hasFixedDvd = items.Any(i => i.Media == "DVD" && !i.MediaAmbiguous);
        var result = new CompatibilityCheck();
        switch (kind)
        {
            case EncoderProfileKind.Ps1Performance:
            case EncoderProfileKind.Ps1Smallest:
                if (hasPs2 || hasDvd)
                {
                    result.Code = "ps1-profile-mismatch";
                    result.RecommendationId = hasPs1 && hasPs2 ? IdManual
                        : hasPs2 ? IdPs2Performance : IdManual;
                }
                break;
            case EncoderProfileKind.Ps2Performance:
            case EncoderProfileKind.Ps2Smallest:
                if (hasPs1)
                {
                    result.Code = "ps2-profile-mismatch";
                    result.RecommendationId = hasPs1 && hasPs2 ? IdManual : IdPs1Performance;
                }
                break;
            case EncoderProfileKind.Manual:
            case EncoderProfileKind.Custom:
                string platform = manual == null ? "Auto"
                    : manual.AutoDetectSystem ? "Auto" : manual.Platform;
                string media = manual?.ForceMedia ?? "";
                if (platform == "PS1" && (hasPs2 || hasDvd))
                {
                    result.Code = "manual-platform-ps1";
                    result.RecommendationId = hasPs2 && hasDvd ? IdManual : hasPs2 ? IdPs2Performance : IdManual;
                }
                else if (platform == "PS2" && hasPs1)
                {
                    result.Code = "manual-platform-ps2";
                    result.RecommendationId = IdPs1Performance;
                }
                else if (media == "CD" && hasFixedDvd)
                {
                    result.Code = "manual-media-cd";
                    result.RecommendationId = IdManual;
                }
                else if (media == "DVD" && hasFixedCd)
                {
                    result.Code = "manual-media-dvd";
                    result.RecommendationId = IdManual;
                }
                break;
        }
        return result;
    }

    public static EncoderProfileKind SuggestProfile(IReadOnlyList<QueueItem> items)
    {
        bool ps1 = items.Any(i => i.System == "PS1");
        bool ps2 = items.Any(i => i.System == "PS2");
        if (ps1 && !ps2) return EncoderProfileKind.Ps1Performance;
        if (ps2 && !ps1) return EncoderProfileKind.Ps2Performance;
        if (ps1 && ps2) return EncoderProfileKind.Manual;
        return EncoderProfileKind.Ps2Performance;
    }

    public static string DescribeOneLine(EffectiveProfile profile, bool localized = true)
    {
        string L(string key) => localized ? Localization.T(key) : key;
        string codecs = profile.UsesWrapper ? L("DEFLATE (chd-v4 wrapper)") : profile.Codecs;
        string hunk = profile.UsesWrapper
            ? "CD 9792 B / DVD 2048 B"
            : profile.Hunk.ToString("N0", CultureInfo.InvariantCulture) + " B";
        return profile.Command + " · CHD v" + profile.ChdVersion + " · " + codecs + " · " + L("Hunk") + " " + hunk;
    }

    public static string Describe(EffectiveProfile profile, bool localized = true)
    {
        string L(string key) => localized ? Localization.T(key) : key;
        string threads = profile.ThreadsAuto
            ? L("Auto") + " (" + profile.Threads + ")" : profile.Threads.ToString();
        return DescribeOneLine(profile, localized) + "\n"
            + L("Threads") + ": " + threads + " · " + L("Verification") + ": " + L("enabled") + " ("
            + (localized ? Localization.T("mandatory") : "mandatory") + ")";
    }

    public static bool IsPs1Only(EncoderSettings settings)
    {
        if (settings == null) return false;
        bool auto = settings.AutoDetectSystem;
        return !auto && settings.Platform == "PS1";
    }

    public static List<string> DescribeCompactSettings(EncoderSettings settings, MediaKind detectedMedia,
        string detectedLabel, bool localized = true)
    {
        string L(string key) => localized ? Localization.T(key) : key;
        string mediaText = detectedMedia == MediaKind.DVD ? "DVD"
            : detectedMedia == MediaKind.CD ? "CD" : L("Unknown");
        if (!string.IsNullOrWhiteSpace(detectedLabel)) mediaText += " — " + detectedLabel;
        var lines = new List<string> { L("Media type") + ": " + mediaText };
        if (IsPs1Only(settings))
        {
            var cd = Resolve(settings, MediaKind.CD);
            lines.Add("CD: " + CompactVariant(cd));
        }
        else if (settings.MediaIsCdOnly())
        {
            lines.Add("CD: " + CompactVariant(Resolve(settings, MediaKind.CD)));
        }
        else if (settings.MediaIsDvdOnly())
        {
            lines.Add("DVD: " + CompactVariant(Resolve(settings, MediaKind.DVD)));
        }
        else
        {
            lines.Add("CD: " + CompactVariant(Resolve(settings, MediaKind.CD)));
            lines.Add("DVD: " + CompactVariant(Resolve(settings, MediaKind.DVD)));
        }
        lines.Add(L("Verification") + ": " + L("enabled"));
        return lines;
    }

    static string CompactVariant(EffectiveProfile profile)
    {
        string codecs = profile.UsesWrapper ? "DEFLATE" : profile.Codecs;
        string hunk = profile.UsesWrapper ? "rel" : profile.Hunk.ToString(CultureInfo.InvariantCulture) + " B";
        return codecs + " · " + hunk + " · CHD v" + profile.ChdVersion;
    }

    public static List<string> DescribeEffectiveSettings(EncoderSettings settings, MediaKind detectedMedia,
        string detectedLabel, bool localized = true)
    {
        string L(string key) => localized ? Localization.T(key) : key;
        var lines = new List<string>();
        string mediaText = detectedMedia == MediaKind.DVD ? "DVD"
            : detectedMedia == MediaKind.CD ? "CD" : L("Unknown");
        if (!string.IsNullOrWhiteSpace(detectedLabel)) mediaText += " — " + detectedLabel;
        lines.Add(L("Media type") + ": " + mediaText);
        if (IsPs1Only(settings))
        {
            var cd = Resolve(settings, MediaKind.CD);
            lines.Add("CD: " + DescribeOneLine(cd, localized));
        }
        else
        {
            if (settings.MediaIsCdOnly())
            {
                var cd = Resolve(settings, MediaKind.CD);
                lines.Add("CD: " + DescribeOneLine(cd, localized));
            }
            else if (settings.MediaIsDvdOnly())
            {
                var dvd = Resolve(settings, MediaKind.DVD);
                lines.Add("DVD: " + DescribeOneLine(dvd, localized));
            }
            else
            {
                var cd = Resolve(settings, MediaKind.CD);
                var dvd = Resolve(settings, MediaKind.DVD);
                lines.Add("CD: " + DescribeOneLine(cd, localized));
                lines.Add("DVD: " + DescribeOneLine(dvd, localized));
            }
        }
        string threads = settings.ThreadsAuto
            ? L("Auto") + " (" + Math.Max(1, MachineInfo.LogicalProcessors) + ")"
            : Math.Max(1, settings.Threads).ToString(CultureInfo.InvariantCulture);
        lines.Add(L("Threads") + ": " + threads);
        lines.Add(L("Verification") + ": " + L("enabled") + " (" + L("mandatory") + ")");
        return lines;
    }
}

static class EncoderSettingsMediaExtensions
{
    public static bool MediaIsCdOnly(this EncoderSettings settings)
    {
        if (settings == null) return false;
        if (settings.AutoDetectSystem) return false;
        if (settings.Platform == "PS1") return true;
        return settings.ForceMedia == "CD";
    }

    public static bool MediaIsDvdOnly(this EncoderSettings settings)
    {
        if (settings == null) return false;
        if (settings.AutoDetectSystem) return false;
        if (settings.Platform == "PS1") return false;
        return settings.ForceMedia == "DVD";
    }
}
