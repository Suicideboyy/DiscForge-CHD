static class AppPaths
{
    static string Root
    {
        get
        {
            string configured = Environment.GetEnvironmentVariable("CHDOPT_DATA_ROOT");
            if (!string.IsNullOrWhiteSpace(configured))
                return Path.GetFullPath(configured.Trim());

            string baseDirectory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string devRoot = Path.GetFullPath(Path.Combine(baseDirectory, "..", ".."));
            string versionsDirectory = Path.GetDirectoryName(devRoot) ?? "";
            if (string.Equals(Path.GetFileName(devRoot), "DEV", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(versionsDirectory), "versions", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(devRoot, "data");
            return null;
        }
    }

    public static bool IsIsolated => !string.IsNullOrWhiteSpace(Root);

    public static string InstanceMutexName
    {
        get
        {
            string root = Root;
            if (string.IsNullOrWhiteSpace(root)) return @"Local\CHDOptimizerDesktop";
            // Windows paths are case-insensitive; canonicalize so differently-cased
            // CHDOPT_DATA_ROOT values map to the same single-instance mutex.
            string canonical = Path.GetFullPath(root).Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
            return @"Local\CHDOptimizerDesktop-" + hash[..12];
        }
    }

    public static string UserData => string.IsNullOrWhiteSpace(Root)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiscForge CHD")
        : Path.Combine(Path.GetFullPath(Root), "DiscForge CHD");

    public static string CacheRoot => string.IsNullOrWhiteSpace(Root)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CHD Optimizer")
        : Path.Combine(Path.GetFullPath(Root), "CHD Optimizer");
}
