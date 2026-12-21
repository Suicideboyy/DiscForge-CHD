
static class ArchiveVolumes
{
    public static IEnumerable<string> GetVolumes(string path)
    {
        string full = Path.GetFullPath(path);
        string name = Path.GetFileName(full), pattern = null;
        var m = Regex.Match(name, @"(?i)^(.*)\.part0*1\.rar$");
        if (m.Success)
        {
            pattern = "^" + Regex.Escape(m.Groups[1].Value) + @"\.part\d+\.rar$";
        }
        else if ((m = Regex.Match(name, @"(?i)^(.*\.(?:7z|zip))\.001$")).Success)
        {
            pattern = "^" + Regex.Escape(m.Groups[1].Value) + @"\.\d{3,}$";
        }
        else if (MediaFiles.Extension(full) == ".rar")
        {
            pattern = "^" + Regex.Escape(Path.GetFileNameWithoutExtension(full)) + @"\.(rar|r\d{2})$";
        }
        if (pattern == null) return new[] { full };
        string directory = Path.GetDirectoryName(full) ?? "";
        return Directory.GetFiles(directory)
            .Where(p => Regex.IsMatch(Path.GetFileName(p), pattern, RegexOptions.IgnoreCase))
            .OrderBy(VolumeNumber)
            .ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Expected next split-volume path that does not exist yet; recorded as a
    /// negative dependency so a later-added volume invalidates cached archive analysis.</summary>
    public static string MissingNextVolume(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string name = Path.GetFileName(full);
            string directory = Path.GetDirectoryName(full) ?? "";
            var volumes = GetVolumes(full).Select(Path.GetFileName).ToList();
            if (volumes.Count == 0) return "";

            var part = volumes.Select(n => Regex.Match(n, @"(?i)^(.*)\.part(\d+)\.rar$"))
                .Where(m => m.Success).ToList();
            if (part.Count > 0 && Regex.IsMatch(name, @"(?i)\.part\d+\.rar$"))
            {
                var first = part[0];
                int width = first.Groups[2].Value.Length;
                var present = part.Select(m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
                    .ToHashSet();
                int next = 1;
                while (present.Contains(next)) next++;
                string nextPath = Path.Combine(directory,
                    first.Groups[1].Value + ".part" + next.ToString("D" + Math.Max(1, width)) + ".rar");
                return File.Exists(nextPath) ? "" : nextPath;
            }

            var numeric = volumes.Select(n => Regex.Match(n, @"(?i)^(.*\.(?:7z|zip))\.(\d+)$"))
                .Where(m => m.Success).ToList();
            if (numeric.Count > 0 && Regex.IsMatch(name, @"(?i)^.*\.(?:7z|zip)\.\d+$"))
            {
                var first = numeric[0];
                int width = first.Groups[2].Value.Length;
                var present = numeric.Select(m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
                    .ToHashSet();
                int next = 1;
                while (present.Contains(next)) next++;
                string nextPath = Path.Combine(directory,
                    first.Groups[1].Value + "." + next.ToString("D" + Math.Max(1, width)));
                return File.Exists(nextPath) ? "" : nextPath;
            }

            if (name.EndsWith(".rar", StringComparison.OrdinalIgnoreCase)
                && !Regex.IsMatch(name, @"(?i)\.part\d+\.rar$"))
            {
                string stem = Path.GetFileNameWithoutExtension(name);
                var present = new HashSet<int>();
                string suffixPattern = "^" + Regex.Escape(stem) + @"\.([r-z])(\d{2})$";
                foreach (string volume in volumes)
                {
                    var m = Regex.Match(volume, suffixPattern, RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    int code = (char.ToLowerInvariant(m.Groups[1].Value[0]) - 'r') * 100
                        + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    present.Add(code);
                }
                int next = 0;
                while (present.Contains(next)) next++;
                char letter = (char)('r' + next / 100);
                string nextPath = Path.Combine(directory, stem + "." + letter
                    + (next % 100).ToString("D2"));
                return File.Exists(nextPath) ? "" : nextPath;
            }
            return "";
        }
        catch (Exception) { return ""; }
    }

    // Keep split volumes in numeric order, with the original RAR header first.
    static int VolumeNumber(string path)
    {
        var match = Regex.Match(Path.GetFileName(path), @"(?i)(?:\.part|\.r|\.)(\d+)(?:\.rar)?$");
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
    }
}
