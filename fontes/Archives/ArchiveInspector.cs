using SharpCompress.Archives;
using SharpCompress.Common;

/// <summary>Bounded archive inspection for queue analysis and pre-conversion
/// selection. Reads listing/names and at most a small prefix of one disc entry;
/// never extracts a complete archive and never performs network requests.</summary>
sealed class ArchiveProbeResult
{
    public bool Valid = true;
    public string Error = "";
    public List<ArchiveEntry> Entries = new();
    public string SerialHint = "";
    public string OriginalSerialHint = "";
    public string Serial = "";
    public string OriginalSerial = "";
    public string System = "";
    public string Media = "";
    public string VolumeLabel = "";
    public string TitleHint = "";
    public string RegionHint = "";
    public string Detection = "";
    public bool PartialHeaderRead;
    public bool HeaderProbeSupported = true;
    public long TotalSize;
}

static class ArchiveInspector
{
    public const int MaxProbeBytes = 512 * 1024;
    public const int MaxCueBytes = 32 * 1024;
    const int MaxProbeCandidates = 2;
    static long lastProbeBytesRead;
    public static long LastProbeBytesRead => Interlocked.Read(ref lastProbeBytesRead);

    static readonly Regex RawSerial = new(
        @"(?<![A-Z0-9])[A-Z]{4}[-_ ]?[0-9]{3}[. _-]?[0-9]{2}(?![A-Z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string RegionFromText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string value = text.ToUpperInvariant();
        if (Regex.IsMatch(value, @"\((?:USA|U|NTSC-U)\)|\[(?:USA|U|NTSC-U)\]|\bNTSC[- ]?U\b|\bAMERICA\b"))
            return "NTSC-U";
        if (Regex.IsMatch(value, @"\((?:EUROPE|EUR|PAL)\)|\[(?:EUROPE|EUR|PAL)\]|\bPAL\b|\bEUROPE\b"))
            return "PAL";
        if (Regex.IsMatch(value, @"\((?:JAPAN|JAP|NTSC-J)\)|\[(?:JAPAN|JAP|NTSC-J)\]|\bNTSC[- ]?J\b|\bJAPAN\b"))
            return "NTSC-J";
        if (Regex.IsMatch(value, @"\bNTSC[- ]?K\b|\bKOREA\b")) return "NTSC-K";
        if (Regex.IsMatch(value, @"\bNTSC[- ]?C\b|\bCHINA\b")) return "NTSC-C";
        if (Regex.IsMatch(value, @"\bNTSC[- ]?T\b|\bTAIWAN\b")) return "NTSC-T";
        return "";
    }

    public static string NormalizedTitleHint(string archivePath, IEnumerable<string> entryKeys = null)
    {
        string title = TitleNormalizer.CleanInputTitle(Path.GetFileNameWithoutExtension(archivePath));
        title = Regex.Replace(title, @"\s*[\[(][A-Za-z]{4}-[0-9]{5}[\])]", " ");
        title = Regex.Replace(title, @"\s+", " ").Trim();
        if (title.Length == 0 && entryKeys != null)
        {
            string first = entryKeys.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(first))
                title = TitleNormalizer.CleanInputTitle(Path.GetFileName(first));
        }
        return title;
    }

    public static ArchiveProbeResult InspectQuick(string path, string destination, CancellationToken token)
        => AnalysisIoGate.Run(() => InspectQuickCore(path, destination, token), token);

    static ArchiveProbeResult InspectQuickCore(string path, string destination, CancellationToken token)
    {
        var result = NewResult(path);
        try
        {
            using var archive = ArchiveReader.OpenArchive(path);
            AnalysisDiagnostics.ArchiveOpened();
            result.HeaderProbeSupported = !archive.IsSolid && archive.Type != ArchiveType.SevenZip;
            result.Entries = ArchiveReader.Validate(archive, destination, token);
            PopulateNameHints(result, path, token);
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ArchiveReader.IsDictionaryLimitError(ex))
        {
            result.Valid = false;
            result.Error = ArchiveReader.DictionaryLimitMessage(ex).Message;
            return result;
        }
        catch (Exception ex)
        {
            result.Valid = false;
            result.Error = ex.Message;
            return result;
        }
    }

    static ArchiveProbeResult NewResult(string path) => new()
    {
        TitleHint = NormalizedTitleHint(path),
        RegionHint = RegionFromText(Path.GetFileNameWithoutExtension(path))
    };

    static void PopulateNameHints(ArchiveProbeResult result, string path, CancellationToken token)
    {
        result.TotalSize = result.Entries.Sum(e => e.Size);
        var keys = result.Entries.Select(e => e.OriginalKey).ToList();
        var serials = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in keys)
        {
            token.ThrowIfCancellationRequested();
            string leaf = Path.GetFileName(key.Replace('\\', '/'));
            foreach (string serial in SerialNormalizer.NormalizeAll(leaf))
                if (seen.Add(serial)) serials.Add(serial);
        }
        if (serials.Count == 0)
            foreach (string serial in SerialNormalizer.NormalizeAll(Path.GetFileName(path)))
                if (seen.Add(serial)) serials.Add(serial);
        if (serials.Count == 1)
        {
            result.SerialHint = serials[0];
            result.OriginalSerialHint = FirstRawSerial(keys, serials[0]) ?? serials[0];
        }
        if (result.RegionHint.Length == 0)
        {
            foreach (string key in keys)
            {
                string region = RegionFromText(key);
                if (region.Length > 0) { result.RegionHint = region; break; }
            }
        }
        if (result.TitleHint.Length == 0)
            result.TitleHint = NormalizedTitleHint(path, keys);
        result.Detection = "Archive listing/names";
    }

    static string FirstRawSerial(IEnumerable<string> keys, string canonical)
    {
        foreach (string key in keys)
        {
            foreach (Match match in RawSerial.Matches(Path.GetFileName(key.Replace('\\', '/'))))
            {
                if (SerialNormalizer.Normalize(match.Value) == canonical) return match.Value;
            }
        }
        return null;
    }

    // Selection-time probe: one archive open for listing/names plus a bounded partial
    // disc header read (never reopens the same archive for hints).
    public static ArchiveProbeResult ProbeSelected(string path, string destination, CancellationToken token)
        => AnalysisIoGate.Run(() => ProbeSelectedCore(path, destination, token), token);

    static ArchiveProbeResult ProbeSelectedCore(string path, string destination, CancellationToken token)
    {
        var result = NewResult(path);
        IArchive archive = null;
        try
        {
            try
            {
                archive = ArchiveReader.OpenArchive(path);
                AnalysisDiagnostics.ArchiveOpened();
                result.HeaderProbeSupported = !archive.IsSolid && archive.Type != ArchiveType.SevenZip;
                result.Entries = ArchiveReader.Validate(archive, destination, token);
                PopulateNameHints(result, path, token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ArchiveReader.IsDictionaryLimitError(ex))
            {
                result.Valid = false;
                result.Error = ArchiveReader.DictionaryLimitMessage(ex).Message;
                return result;
            }
            catch (Exception ex)
            {
                result.Valid = false;
                result.Error = ex.Message;
                return result;
            }
            Interlocked.Exchange(ref lastProbeBytesRead, 0);
            try
            {
                int remainingBudget = MaxProbeBytes;
                var candidates = SelectCandidates(archive, result.Entries, token, ref remainingBudget);
                string headerSerial = "", headerOriginal = "", headerSystem = "", headerMedia = "", volume = "";
                foreach (var candidate in candidates.Take(MaxProbeCandidates))
                {
                    token.ThrowIfCancellationRequested();
                    if (remainingBudget <= 0) break;
                    byte[] prefix = ReadEntryPrefix(archive, candidate.Key,
                        Math.Min(MaxProbeBytes, remainingBudget), token);
                    if (prefix.Length == 0) continue;
                    remainingBudget = Math.Max(0, remainingBudget - prefix.Length);
                    result.PartialHeaderRead = true;
                    var identity = SystemClassifier.DetectIdentityFromPrefix(prefix, candidate.Key,
                        candidate.Size, token);
                    if (identity.VolumeLabel.Length > 0) volume = identity.VolumeLabel;
                    if (identity.System is "PS1" or "PS2")
                    {
                        headerSystem = identity.System;
                        headerMedia = identity.Media;
                    }
                    if (SerialNormalizer.IsCanonical(identity.Serial))
                    {
                        headerSerial = identity.Serial;
                        headerOriginal = identity.OriginalSerial.Length > 0
                            ? identity.OriginalSerial : identity.Serial;
                    }
                    if (headerSystem.Length > 0 && headerSerial.Length > 0) break;
                }
                result.System = headerSystem;
                result.Media = headerMedia;
                result.VolumeLabel = volume;
                if (headerSerial.Length > 0)
                {
                    result.Serial = headerSerial;
                    result.OriginalSerial = headerOriginal;
                    result.Detection = "Bounded archive header";
                }
                else if (SerialNormalizer.IsCanonical(result.SerialHint))
                {
                    result.Serial = result.SerialHint;
                    result.OriginalSerial = result.OriginalSerialHint;
                    result.Detection = string.IsNullOrEmpty(result.Detection)
                        ? "Archive internal names" : result.Detection;
                }
                if (result.Detection.Length == 0 || result.PartialHeaderRead)
                    result.Detection = "Bounded archive header + names";
                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                // Listing succeeded; partial header probing is best-effort. Keep name hints.
                result.Error = ex.Message;
                return result;
            }
        }
        finally
        {
            try { archive?.Dispose(); } catch (Exception) { }
        }
    }

    sealed record Candidate(string Key, long Size);

    static List<Candidate> SelectCandidates(IArchive archive, List<ArchiveEntry> entries,
        CancellationToken token, ref int remainingBudget)
    {
        var result = new List<Candidate>();
        // CUE entries can reference a BIN/IMG entry inside the archive; read only the
        // small cue text, within the single shared probe byte budget.
        int cueScanned = 0;
        foreach (var cue in entries.Where(e => MediaFiles.Extension(e.OriginalKey) == ".cue"))
        {
            token.ThrowIfCancellationRequested();
            if (remainingBudget <= 0 || cueScanned >= 64) break;
            cueScanned++;
            byte[] cueBytes = ReadEntryPrefix(archive, cue.OriginalKey,
                Math.Min(MaxCueBytes, remainingBudget), token);
            if (cueBytes.Length == 0) continue;
            remainingBudget = Math.Max(0, remainingBudget - cueBytes.Length);
            string cueText = Encoding.UTF8.GetString(cueBytes);
            var match = Regex.Match(cueText, @"(?im)^\s*FILE\s+(?:""([^""]+)""|(\S+))\s+\S+");
            if (!match.Success) continue;
            string reference = (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value)
                .Replace('\\', '/');
            string leaf = Path.GetFileName(reference);
            var target = entries.FirstOrDefault(e => string.Equals(Path.GetFileName(e.OriginalKey.Replace('\\', '/')),
                leaf, StringComparison.OrdinalIgnoreCase));
            if (target != null) result.Add(new Candidate(target.OriginalKey, target.Size));
        }
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            string ext = MediaFiles.Extension(entry.OriginalKey);
            if (ext is ".iso" or ".bin" or ".img")
                result.Add(new Candidate(entry.OriginalKey, entry.Size));
        }
        return result.GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First()).ToList();
    }

    static byte[] ReadEntryPrefix(IArchive archive, string key, int maxBytes, CancellationToken token)
    {
        try
        {
            var target = archive.Entries.FirstOrDefault(e =>
                !e.IsDirectory && string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase));
            if (target == null) return Array.Empty<byte>();
            if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
            {
                // P1.6.2: SharpCompress 7z/solid sequential readers can read-ahead or
                // decompress a large solid block even when only a small prefix of the
                // first entry is requested (observed large I/O on real 7z archives).
                // Never decompress solid/7z archives for identification; use names only.
                return Array.Empty<byte>();
            }
            using (var stream = target.OpenEntryStream())
                return ReadBounded(stream, maxBytes, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Array.Empty<byte>(); }
    }

    static byte[] ReadBounded(Stream input, int maxBytes, CancellationToken token)
    {
        using var memory = new MemoryStream();
        byte[] buffer = new byte[65536];
        int remaining = maxBytes;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            int count = input.Read(buffer, 0, Math.Min(buffer.Length, remaining));
            if (count <= 0) break;
            memory.Write(buffer, 0, count);
            Interlocked.Add(ref lastProbeBytesRead, count);
            remaining -= count;
        }
        return memory.ToArray();
    }
}
