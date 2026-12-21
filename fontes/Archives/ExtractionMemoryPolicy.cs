using SharpCompress.Common;

/// <summary>
/// Bounded, RAM-proportional dictionary limits for archive extraction.
/// SharpCompress 0.50.12 defaults LZMA/LZMA2 dictionaries to 64 MiB, which rejects valid
/// trusted Redump-style 7z archives that retain 128 MiB-class LZMA2 history. The shipped
/// policy raises the cap once at startup (128 MiB floor, 256 MiB on >=8 GiB machines);
/// a validated manual choice (max 512 MiB, >=16 GiB only) may raise it further. Never
/// infinite, never per-request. One extractor runs at a time, so the aggregate worst-case
/// window equals this single cap.
/// </summary>
static class ExtractionMemoryPolicy
{
    public const long MiB = 1024L * 1024;
    public const int FloorMiB = 128;
    public const int AutoCeilingMiB = 256;
    public const int AbsoluteCeilingMiB = 512;
    public static readonly int[] ManualChoicesMiB = { 0, 64, 128, 256, 512 };

    static long appliedBytes;
    static bool applied;

    public static long CurrentLimitBytes => Interlocked.Read(ref appliedBytes);

    public static long AutoLimitBytes(long totalRamBytes)
    {
        if (totalRamBytes >= 8L * 1024 * MiB) return AutoCeilingMiB * MiB;
        return FloorMiB * MiB;
    }

    public static long ResolveBytes(int manualMiB, long totalRamBytes) =>
        manualMiB <= 0 ? AutoLimitBytes(totalRamBytes) : manualMiB * MiB;

    public static string ValidateManual(int manualMiB, long totalRamBytes)
    {
        if (!ManualChoicesMiB.Contains(manualMiB))
            return "Extraction memory limit must be Auto, 64, 128, 256 or 512 MiB. / "
                + "O limite de memória de extração deve ser Automático, 64, 128, 256 ou 512 MiB.";
        if (manualMiB == 512 && totalRamBytes < 16L * 1024 * MiB)
            return "512 MiB extraction memory requires at least 16 GiB of RAM. / "
                + "512 MiB de memória de extração exige pelo menos 16 GiB de RAM.";
        return "";
    }

    /// <summary>Apply once per run, before any archive is opened. Returns the applied bytes.</summary>
    public static long ApplyAtStartup(int manualMiB = 0, long? totalRamBytes = null)
    {
        long ram = totalRamBytes ?? MachineInfo.TotalPhysicalMemoryBytes;
        // Defense in depth: any tier above 256 MiB is never applied below 16 GiB RAM,
        // and unknown manual values fall back to automatic, even if a caller skipped
        // ValidateManual.
        if (!ManualChoicesMiB.Contains(manualMiB)) manualMiB = 0;
        if (manualMiB > 256 && ram < 16L * 1024 * MiB) manualMiB = 0;
        long bytes = ResolveBytes(manualMiB, ram);
        bytes = Math.Clamp(bytes, 64 * MiB, AbsoluteCeilingMiB * MiB);
        if (!applied || Interlocked.Read(ref appliedBytes) != bytes)
        {
            DictionarySizeLimits.Lzma2 = bytes;
            DictionarySizeLimits.Lzma = bytes;
            Interlocked.Exchange(ref appliedBytes, bytes);
            applied = true;
        }
        return bytes;
    }

    public static string DescribeApplied() =>
        CurrentLimitBytes > 0
            ? (CurrentLimitBytes / MiB) + " MiB"
            : (AutoLimitBytes(MachineInfo.TotalPhysicalMemoryBytes) / MiB) + " MiB";
}
