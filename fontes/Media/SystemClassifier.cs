// Reads the ISO 9660 primary volume descriptor, root directory and SYSTEM.CNF.
// Disc size and serial alone are not proof of a console generation: both PS1
// and PS2 can use CDs. Only bounded sectors are read (PVD + directory + CNF).
sealed record DiscIdentity(
    string System, string Serial, string OriginalSerial, string VolumeLabel, string BootFile, string Media);

static class SystemClassifier
{
    public static string Detect(string path, string cueText, string root)
        => Detect(path, cueText, root, out _);

    public static string Detect(string path, string cueText, string root, out string serial)
    {
        var identity = DetectIdentity(path, cueText, root);
        serial = identity.Serial;
        return identity.System;
    }

    public static DiscIdentity DetectIdentity(string path, string cueText, string root,
        bool allowPartialRaw = false, CancellationToken token = default,
        int? rawModeOverride = null)
    {
        token.ThrowIfCancellationRequested();
        string image = path;
        int sector = 2048, offset = 0;
        if (MediaFiles.Extension(path) == ".cue")
        {
            var match = Regex.Match(cueText ?? File.ReadAllText(path),
                "(?ims)^[ \\t]*FILE[ \\t]+(?:\"([^\"]+)\"|(\\S+))[ \\t]+\\S+[^\\r\\n]*\\r?\\n"
                + "(?:(?!^[ \\t]*(?:TRACK|FILE)\\b)[^\\r\\n]*\\r?\\n)*"
                + "[ \\t]*TRACK[ \\t]+\\d+[ \\t]+(MODE[12]/(?:2352|2048))");
            if (!match.Success)
                return Empty();

            string relative = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            image = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, relative));
            if (!FileSystemPaths.IsInside(image, root))
                throw new IOException("CUE reference is outside the input directory.");

            FileSystemPaths.EnsureNoLinks(image);
            if (match.Groups[3].Value.EndsWith("2352", StringComparison.Ordinal))
            {
                sector = 2352;
                offset = match.Groups[3].Value.StartsWith("MODE2", StringComparison.OrdinalIgnoreCase)
                    ? 24 : 16;
            }
        }
        else if (MediaFiles.Extension(path) is ".bin" or ".img")
        {
            int mode = rawModeOverride ?? MediaFiles.ReadRawMode(path, MediaFiles.RawProbeSectors, allowPartialRaw);
            if (mode > 0)
            {
                sector = 2352;
                offset = mode == 2 ? 24 : 16;
            }
        }

        using var stream = new FileStream(image, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        token.ThrowIfCancellationRequested();
        return ParseIdentity(stream, stream.Length, sector, offset, token);
    }

    // Bounded prefix variant used by archive selection probes. Only the supplied
    // prefix is parsed; totalLength is used only for CD/DVD media capacity hints.
    public static DiscIdentity DetectIdentityFromPrefix(byte[] prefix, string fileName, long totalLength,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (prefix == null || prefix.Length < 2048) return Empty();
        string ext = MediaFiles.Extension(fileName);
        int sector = 2048, offset = 0;
        if (ext is ".bin" or ".img")
        {
            int mode = DetectRawModePrefix(prefix);
            if (mode > 0)
            {
                sector = 2352;
                offset = mode == 2 ? 24 : 16;
            }
            else if (totalLength <= 0 || totalLength % 2048 != 0)
            {
                return Empty();
            }
        }
        using var stream = new MemoryStream(prefix, false);
        return ParseIdentity(stream, totalLength > 0 ? totalLength : prefix.Length, sector, offset, token);
    }

    static int DetectRawModePrefix(byte[] data)
    {
        int sectors = Math.Min(data.Length / 2352, MediaFiles.RawProbeSectors);
        for (int index = 0; index < sectors; index++)
        {
            int pos = index * 2352;
            if (data[pos] == 0 && data[pos + 11] == 0 && data[pos + 15] is 1 or 2)
            {
                bool sync = true;
                for (int i = 1; i <= 10; i++)
                    if (data[pos + i] != 0xFF) { sync = false; break; }
                if (sync) return data[pos + 15];
            }
        }
        return 0;
    }

    static DiscIdentity ParseIdentity(Stream stream, long totalLength, int sector, int offset,
        CancellationToken token)
    {
        byte[] pvd = ReadSector(stream, 16, sector, offset, token);
        if (pvd.Length != 2048 || pvd[0] != 1
            || Encoding.ASCII.GetString(pvd, 1, 5) != "CD001")
            return Empty();

        string volume = Encoding.ASCII.GetString(pvd, 40, 32).Trim('\0', ' ');
        int rootSector = BitConverter.ToInt32(pvd, 158);
        int rootLength = BitConverter.ToInt32(pvd, 166);
        if (rootSector < 0 || rootLength < 1 || rootLength > 16 * 1024 * 1024)
            return new DiscIdentity("", "", "", volume, "", GuessMedia(sector, totalLength));

        byte[] directory = ReadExtent(stream, rootSector, rootLength, sector, offset, token);
        for (int i = 0; i < directory.Length;)
        {
            int length = directory[i];
            if (length == 0)
            {
                i = (i / 2048 + 1) * 2048;
                continue;
            }

            if (length < 34 || i + length > directory.Length)
            {
                break;
            }

            int nameLength = directory[i + 32];
            if (nameLength <= length - 33)
            {
                string name = Encoding.ASCII.GetString(directory, i + 33, nameLength);
                if (Regex.IsMatch(name, @"(?i)^SYSTEM\.CNF(?:;\d+)?$"))
                {
                    int start = BitConverter.ToInt32(directory, i + 2);
                    int size = BitConverter.ToInt32(directory, i + 10);
                    if (start < 0 || size < 1 || size > 64 * 1024)
                        return new DiscIdentity("", "", "", volume, "", GuessMedia(sector, totalLength));

                    string cnf = Encoding.ASCII.GetString(ReadExtent(stream, start, size, sector, offset, token));
                    return ParseCnf(cnf, volume, sector, totalLength);
                }
            }

            i += length;
        }

        return new DiscIdentity("", "", "", volume, "", GuessMedia(sector, totalLength));
    }

    static DiscIdentity Empty() => new("", "", "", "", "", "");

    static DiscIdentity ParseCnf(string cnf, string volume, int sector, long totalLength)
    {
        var boot2 = Regex.Match(cnf,
            @"(?im)^\s*BOOT2\s*=\s*cdrom0?:\s*[\\/]*([^\s\r\n;]+)");
        var boot1 = Regex.Match(cnf,
            @"(?im)^\s*BOOT\s*=\s*cdrom0?:\s*[\\/]*([^\s\r\n;]+)");
        // A disc declaring both boot generations is not unambiguous.
        if (boot2.Success == boot1.Success)
            return new DiscIdentity("", "", "", volume, "", GuessMedia(sector, totalLength));
        string system = boot2.Success ? "PS2" : "PS1";
        string bootPath = (boot2.Success ? boot2 : boot1).Groups[1].Value.Trim();
        string bootFile = Path.GetFileName(bootPath.Replace('\\', '/'));
        var serialMatch = Regex.Match(bootFile,
            @"(?i)([A-Z]{4})[_-](\d{3})[.\-_](\d{2})");
        string original = serialMatch.Success ? serialMatch.Value : "";
        string serial = SerialNormalizer.Normalize(original);
        return new DiscIdentity(system, serial, original, volume, bootFile, GuessMedia(sector, totalLength));
    }

    static string GuessMedia(int sector, long length)
    {
        if (sector == 2352) return "CD";
        if (length <= 0 || length % 2048 != 0) return "";
        return length > QueueAnalyzer.MaxCdBytes ? "DVD" : "CD";
    }

    static byte[] ReadSector(Stream stream, int index, int sector, int offset,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long position = (long)index * sector + offset;
        if (index < 0 || position < 0 || position + 2048 > stream.Length)
            return Array.Empty<byte>();

        var bytes = new byte[2048];
        stream.Position = position;
        stream.ReadExactly(bytes);
        return bytes;
    }

    static byte[] ReadExtent(Stream stream, int start, int length, int sector, int offset,
        CancellationToken token)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i += 2048)
        {
            token.ThrowIfCancellationRequested();
            var block = ReadSector(stream, start + i / 2048, sector, offset, token);
            if (block.Length == 0)
                return Array.Empty<byte>();

            Array.Copy(block, 0, bytes, i, Math.Min(2048, length - i));
        }

        return bytes;
    }
}
