using SharpCompress.Archives;
using SharpCompress.Archives.GZip;
using SharpCompress.Common;

sealed class ArchiveReader
{
    readonly Action<string> report;
    readonly Action<string, bool> onPartialDisc;
    readonly Action<double> progress;
    static readonly uint[] Crc32Table = BuildCrc32Table();

    // Test seams: deterministic throttling/probe timing controls for P1.3/P1.4 tests.
    internal static Func<string, long> FreeSpaceForTest;
    internal static int TestChunkDelayMs { get; set; }
    internal const int PartialProbeThresholdBytes = 64 * 1024;

    internal static bool IsDictionaryLimitError(Exception ex)
    {
        string message = ex.Message ?? "";
        return ex is SharpCompress.Common.InvalidFormatException
            && message.Contains("dictionary")
            && (message.Contains("exceed") || message.Contains("needs at least"));
    }

    internal static IOException DictionaryLimitMessage(Exception ex)
    {
        string message = ex.Message ?? "";
        string need = "unknown";
        string limit = ExtractionMemoryPolicy.CurrentLimitBytes > 0
            ? ExtractionMemoryPolicy.CurrentLimitBytes.ToString(CultureInfo.InvariantCulture)
            : "unknown";
        var needMatch = Regex.Match(message, @"needs at least (\d+)");
        if (needMatch.Success) need = needMatch.Groups[1].Value;
        var sizeMatch = Regex.Match(message, @"dictionary size (\d+)");
        if (sizeMatch.Success) need = sizeMatch.Groups[1].Value;
        var limitMatch = Regex.Match(message, @"(?:configured limit of|maximum of) (\d+)");
        if (limitMatch.Success) limit = limitMatch.Groups[1].Value;
        return new IOException(
            "This archive needs an extraction dictionary larger than the configured limit of "
            + limit + " bytes (reported need: at least " + need + " bytes). "
            + "This does not necessarily mean the archive is damaged. "
            + "Increase the extraction memory limit in Settings (current limit: "
            + limit + " bytes). / "
            + "Este arquivo precisa de um dicionário de extração maior que o limite "
            + "configurado de " + limit + " bytes (necessidade relatada: pelo menos "
            + need + " bytes). Isso não significa necessariamente que o arquivo está "
            + "danificado. Aumente o limite de memória de extração nas Configurações "
            + "(limite atual: " + limit + " bytes).");
    }

    internal static void EnsureFreeSpace(string destination, long unpackedTotal)
    {
        if (unpackedTotal < 0) return;
        string root = Path.GetPathRoot(Path.GetFullPath(destination)) ?? destination;
        long free;
        try
        {
            free = FreeSpaceForTest != null
                ? FreeSpaceForTest(root)
                : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception)
        {
            return;
        }
        long margin = unpackedTotal / 10 + 64L * 1024 * 1024;
        long required = unpackedTotal > long.MaxValue - margin
            ? long.MaxValue : unpackedTotal + margin;
        if (free < required)
            throw new IOException(
                "Not enough free space to extract: needs about " + required
                + " bytes (unpacked " + unpackedTotal + " bytes plus margin), available "
                + free + " bytes at " + root + ". / Espaço livre insuficiente para "
                + "extrair: são necessários cerca de " + required + " bytes "
                + "(descompactado " + unpackedTotal + " bytes mais margem), disponíveis "
                + free + " bytes em " + root + ".");
    }

    public ArchiveReader(Action<string> report, Action<string, bool> onPartialDisc = null,
        Action<double> progress = null)
    {
        this.report = report;
        this.onPartialDisc = onPartialDisc;
        this.progress = progress;
    }

    public static IEnumerable<string> GetVolumes(string path) => ArchiveVolumes.GetVolumes(path);

    static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            table[i] = value;
        }
        return table;
    }

    static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            crc = Crc32Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    internal static IArchive OpenArchive(string path)
    {
        var volumes = GetVolumes(path).Select(p => new FileInfo(p)).ToArray();
        // SharpCompress 0.50.12 filters GZip containers from ArchiveFactory when they are compressed TAR streams.
        if (volumes.Length == 1 && GZipArchive.IsGZipFile(path))
            return GZipArchive.OpenArchive(path);
        return volumes.Length > 1 ? ArchiveFactory.OpenArchive(volumes) : ArchiveFactory.OpenArchive(path);
    }

    // Validate paths before creating files; archives may not contain links or duplicate names.
    internal static List<ArchiveEntry> Validate(IArchive archive, string destination, CancellationToken token)
    {
        var entries = new List<ArchiveEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!string.IsNullOrEmpty(entry.LinkTarget)
                || entry is SharpCompress.Common.Zip.ZipEntry zip
                && ((zip.Attrib.GetValueOrDefault() >> 16) & 0xF000) == 0xA000)
                throw new IOException("Archive contains links.");
            if (entry.IsEncrypted)
                throw new IOException("Archive requires a password.");
            string target = FileSystemPaths.ResolveArchivePath(destination, entry.Key);
            if (!seen.Add(target))
                throw new IOException("Duplicate archive paths.");
            if (!entry.IsDirectory)
                entries.Add(new ArchiveEntry { Path = target, Size = entry.Size, OriginalKey = entry.Key });
        }
        if (entries.Count == 0)
            throw new IOException("Empty archive.");
        return entries;
    }

    public Task<List<ArchiveEntry>> ListAsync(string path, string destination,
        CancellationToken? token = null)
    {
        CancellationToken effective = token ?? Engine.Token;
        effective.ThrowIfCancellationRequested();
        try
        {
            using var archive = OpenArchive(path);
            return Task.FromResult(Validate(archive, destination, effective));
        }
        catch (Exception ex) when (IsDictionaryLimitError(ex))
        {
            throw DictionaryLimitMessage(ex);
        }
    }

    // Solid and 7z formats require a sequential reader; ordinary RARs use independent entries.
    public async Task ExtractAsync(string path, string destination, CancellationToken? token = null)
    {
        CancellationToken effective = token ?? Engine.Token;
        effective.ThrowIfCancellationRequested();
        try
        {
            await ExtractCoreAsync(path, destination, effective).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            report("Cancelando: extração interrompida.");
            throw;
        }
        catch (Exception ex) when (IsDictionaryLimitError(ex))
        {
            throw DictionaryLimitMessage(ex);
        }
    }

    async Task ExtractCoreAsync(string path, string destination, CancellationToken token)
    {
        using var archive = OpenArchive(path);
        var listed = Validate(archive, destination, token);
        long total = listed.Sum(e => e.Size), done = 0;
        int lastPercent = -1;
        byte[] buffer = new byte[131072];
        bool verifyZipCrc = archive.Type == ArchiveType.Zip;
        EnsureFreeSpace(destination, total);
        progress?.Invoke(0);
        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                token.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory) continue;
                using var input = reader.OpenEntryStream();
                await CopyEntryAsync(reader.Entry, input).ConfigureAwait(false);
            }
        }
        else
        {
            foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
            {
                token.ThrowIfCancellationRequested();
                using var input = entry.OpenEntryStream();
                await CopyEntryAsync(entry, input).ConfigureAwait(false);
            }
        }

        // Read to EOF so inner checks and explicit ZIP CRC32 validation complete before encoding.
        async Task CopyEntryAsync(IEntry entry, Stream input)
        {
            if (!string.IsNullOrEmpty(entry.LinkTarget))
                throw new IOException("Link not allowed.");
            string target = FileSystemPaths.ResolveArchivePath(destination, entry.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            FileSystemPaths.EnsureNoLinks(target);
            bool created = false;
            string candidateExtension = Path.GetExtension(entry.Key).ToLowerInvariant();
            bool partialCandidate = onPartialDisc != null
                && candidateExtension is ".iso" or ".bin" or ".img";
            long probeStep = Math.Min(PartialProbeThresholdBytes, Math.Max(1, entry.Size));
            long nextProbeAt = probeStep;
            try
            {
                await using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write,
                    FileShare.Read, buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    created = true;
                    long written = 0;
                    uint crc = 0xFFFFFFFFu;
                    int count;
                    // SharpCompress RAR async reads can overrun entry boundaries; use checked sync reads.
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        count = input.Read(buffer, 0, buffer.Length);
                        if (count <= 0) break;
                        written += count;
                        if (written > entry.Size)
                            throw new IOException("Extracted size differs from archive listing.");
                        if (verifyZipCrc)
                            crc = UpdateCrc32(crc, buffer.AsSpan(0, count));
                        await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                        if (partialCandidate && written >= nextProbeAt && written < entry.Size)
                        {
                            nextProbeAt = written + Math.Max(PartialProbeThresholdBytes, probeStep);
                            probeStep = Math.Min(long.MaxValue / 2, probeStep * 2);
                            await output.FlushAsync(token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            onPartialDisc(target, false);
                        }
                        done += count;
                        int percent = (int)(100.0 * done / Math.Max(1, total));
                        if (percent != lastPercent)
                        {
                            report("Etapa: " + percent + "%");
                            progress?.Invoke(percent / 100.0);
                            lastPercent = percent;
                        }
                        if (TestChunkDelayMs > 0)
                            await Task.Delay(TestChunkDelayMs, token).ConfigureAwait(false);
                    }
                    if (written != entry.Size)
                        throw new IOException("Incomplete extraction.");
                    if (verifyZipCrc)
                    {
                        uint expected = unchecked((uint)entry.Crc);
                        uint actual = ~crc;
                        if (actual != expected)
                            throw new IOException(
                                $"CRC32 mismatch for archive entry '{entry.Key}': expected 0x{expected:X8}, actual 0x{actual:X8}. / "
                                + $"CRC32 inválido para o arquivo '{entry.Key}': esperado 0x{expected:X8}, obtido 0x{actual:X8}.");
                    }
                }
                // Completed entry: validate final layout/CRC before a final probe.
                if (partialCandidate)
                {
                    token.ThrowIfCancellationRequested();
                    onPartialDisc(target, true);
                }
            }
            catch
            {
                if (created)
                {
                    try { File.Delete(target); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                throw;
            }
        }
        progress?.Invoke(1.0);
    }
}
