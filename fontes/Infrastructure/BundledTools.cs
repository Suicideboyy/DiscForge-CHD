
static class BundledTools
{
    public const string AmdResourceName = "chdman-amd-zen3.exe";
    public const string GenericResourceName = "chdman-x64.exe";
    public const string V4ResourceName = "chd-v4.exe";
    public const string AmdSha256 = "a0ad59cbd71828af97172c0779a37a15166f80e0a8d5c0bb1b7d33be93786122";
    public const string GenericSha256 = "284a40208b1f46f5b25d963d5119bb051848baa803aa95fc678e9ec5d2b4dc54";
    public const string V4Sha256 = "8e11a69929a8e833f632d1959b1aae1d2cfcc1d9c4c181473bfd7f2ede6458b0";

    sealed class ToolState
    {
        public string Tools = "";
        public ChdmanSelection Selection;
        public string PreparationError = "";
    }

    static readonly object Gate = new();
    static readonly CpuFacts cpu = ChdmanSelector.Detect();
    static ToolState state = new();
    static string lastLoggedSelection;
    static readonly Dictionary<string, (long Length, long Ticks, string Hash)> hashCache =
        new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, (long Length, long Ticks, string Expected, bool Success, string Detail)>
        probeCache = new(StringComparer.OrdinalIgnoreCase);
    static long hashBytesRead;
    static long probeRuns;

    static ToolState Current => Volatile.Read(ref state) ?? new ToolState();
    public static string Tools => Current.Tools;
    public static ChdmanSelection Selection => Current.Selection;
    public static string PreparationError => Current.PreparationError;
    public static CpuFacts Cpu => cpu;
    internal static long HashBytesRead => Interlocked.Read(ref hashBytesRead);
    internal static long ProbeRuns => Interlocked.Read(ref probeRuns);
    internal static void ResetDiagnostics()
    {
        Interlocked.Exchange(ref hashBytesRead, 0);
        Interlocked.Exchange(ref probeRuns, 0);
    }

    public static void ValidateSelectedTools(EncoderSettings settings) =>
        Validate(settings.ChdmanPath, ".exe");

    static void Validate(string path, string extension)
    {
        if (String.IsNullOrWhiteSpace(path)) return;
        string full = Path.GetFullPath(path);
        if (!File.Exists(full) || !Path.GetExtension(full).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Invalid tool path: " + path);
        FileSystemPaths.EnsureNoLinks(full);
    }

    // Stages the selected CHDman and preserved v4 wrapper in an isolated,
    // pinned-SHA-256-verified cache. Startup probing happens here, before any
    // conversion starts, so a failed optimized binary can safely fall back.
    public static string Stage(EncoderSettings settings = null)
    {
        lock (Gate)
        {
            Mutex cacheMutex = null;
            bool mutexEntered = false;
            var previous = Current;
            try
            {
                if (settings != null) ValidateSelectedTools(settings);
                var asm = Assembly.GetExecutingAssembly();
                string id = FileHashCached(asm.Location)[..16];

                string customPath = settings == null ? "" : (settings.ChdmanPath ?? "").Trim();
                string customHash = String.IsNullOrWhiteSpace(customPath) ? "" : FileHashCached(customPath);
                byte[] signature = customHash.Length == 0
                    ? Array.Empty<byte>() : Convert.FromHexString(customHash);
                id += "-" + Convert.ToHexString(SHA256.HashData(signature))[..12];

                string root = Environment.GetEnvironmentVariable("CHDOPT_TEST_CACHE");
                if (String.IsNullOrEmpty(root))
                    root = Path.Combine(AppPaths.CacheRoot, "tools");

                string tools = Path.Combine(root, id);
                string mutexName = "Local\\DiscForgeToolCache-"
                    + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tools)))[..20];
                cacheMutex = new Mutex(false, mutexName);
                try
                {
                    mutexEntered = cacheMutex.WaitOne(TimeSpan.FromSeconds(30));
                }
                catch (AbandonedMutexException)
                {
                    mutexEntered = true; // owner crashed while holding the cache lock
                }
                if (!mutexEntered)
                    throw new IOException("Timed out waiting for another process to finish staging bundled tools.");
                Directory.CreateDirectory(tools);
                FileSystemPaths.EnsureNoLinks(tools);
                CleanupStaleToolLeftovers(tools);

                StageResource(asm, AmdResourceName, Path.Combine(tools, AmdResourceName), AmdSha256);
                StageResource(asm, GenericResourceName, Path.Combine(tools, GenericResourceName), GenericSha256);
                StageResource(asm, V4ResourceName, Path.Combine(tools, V4ResourceName), V4Sha256);

                ChdmanSelection selection;
                if (!String.IsNullOrWhiteSpace(customPath))
                {
                    string file = Path.Combine(tools, ChdmanSelector.CustomFileName);
                    FileSystemPaths.EnsureNoLinks(file);
                    if (!File.Exists(file) || !FileHashCached(file).Equals(customHash,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] data = File.ReadAllBytes(customPath);
                        WriteAndVerify(file, data, customHash);
                    }
                    var probe = ProbeStartupCached(file, customHash);
                    if (!probe.Success)
                        throw new IOException("Custom chdman startup validation failed: " + probe.Detail);
                    selection = ChdmanSelector.SelectCustom(customPath);
                }
                else
                {
                    string preference = ChdmanSelector.NormalizePreference(
                        settings?.ChdmanPreference ?? ChdmanSelector.PreferenceAuto);
                    selection = ChdmanSelector.ResolveChdman(cpu, preference, variant =>
                    {
                        bool amd = variant == ChdmanVariant.AmdZen3;
                        string file = Path.Combine(tools, amd ? AmdResourceName : GenericResourceName);
                        return ProbeStartupCached(file, amd ? AmdSha256 : GenericSha256);
                    });
                }

                // Publish the complete state atomically only after all verification succeeds.
                Volatile.Write(ref state, new ToolState
                {
                    Tools = tools, Selection = selection, PreparationError = ""
                });
                LogSelection(selection);
                return tools;
            }
            catch (Exception ex)
            {
                Volatile.Write(ref state, new ToolState
                {
                    Tools = previous?.Tools ?? "",
                    Selection = null,
                    PreparationError = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message
                });
                throw;
            }
            finally
            {
                if (mutexEntered)
                {
                    try { cacheMutex.ReleaseMutex(); } catch (Exception) { }
                }
                cacheMutex?.Dispose();
            }
        }
    }

    static void CleanupStaleToolLeftovers(string tools)
    {
        try
        {
            DateTime cutoff = DateTime.UtcNow - TimeSpan.FromHours(1);
            foreach (string file in Directory.GetFiles(tools))
            {
                string name = Path.GetFileName(file);
                if (!name.StartsWith("stop-", StringComparison.OrdinalIgnoreCase)
                    && !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static void StageResource(Assembly asm, string resourceName, string file, string expectedHash)
    {
        FileSystemPaths.EnsureNoLinks(file);
        if (File.Exists(file) && FileHashCached(file).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            return;

        using var resource = asm.GetManifestResourceStream(resourceName);
        if (resource == null) throw new IOException("Missing embedded component: " + resourceName);
        using var memory = new MemoryStream();
        resource.CopyTo(memory);
        byte[] data = memory.ToArray();
        string actual = Convert.ToHexString(SHA256.HashData(data));
        if (!actual.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Integrity mismatch for embedded component " + resourceName
                + ": expected " + expectedHash + ", got " + actual);
        WriteAndVerify(file, data, expectedHash);
    }

    static void WriteAndVerify(string file, byte[] data, string expectedHash)
    {
        string temp = file + ".extract-" + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            if (!FileHashRaw(temp).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Extracted component failed integrity verification: " + Path.GetFileName(file));

            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        try { File.SetAttributes(file, FileAttributes.Normal); } catch (Exception) { }
                    }
                    File.Move(temp, file, true);
                    break;
                }
                catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(20 * (attempt + 1));
                }
            }
            if (!File.Exists(file) || !FileHashRaw(file).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Extracted component failed integrity verification: " + Path.GetFileName(file));
            string full = Path.GetFullPath(file);
            var info = new FileInfo(full);
            hashCache[full] = (info.Length, info.LastWriteTimeUtc.Ticks,
                expectedHash.ToUpperInvariant());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("Unable to extract component " + Path.GetFileName(file) + ": " + ex.Message, ex);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
        }
    }

    static StartupProbeResult ProbeStartupCached(string executable, string expectedHash)
    {
        string full = Path.GetFullPath(executable);
        var info = new FileInfo(full);
        if (!info.Exists)
            return new StartupProbeResult { Success = false, Detail = "startup probe file missing" };
        long length = info.Length, ticks = info.LastWriteTimeUtc.Ticks;
        if (probeCache.TryGetValue(full, out var cached)
            && cached.Length == length && cached.Ticks == ticks
            && string.Equals(cached.Expected, expectedHash, StringComparison.OrdinalIgnoreCase))
            return new StartupProbeResult { Success = cached.Success, Detail = cached.Detail };
        var result = ProbeStartup(full);
        probeCache[full] = (length, ticks, expectedHash, result.Success, result.Detail);
        return result;
    }

    static StartupProbeResult ProbeStartup(string executable)
    {
        try
        {
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(executable)
            };
            start.ArgumentList.Add("listtemplates");
            using var process = Process.Start(start);
            if (process == null)
                return new StartupProbeResult { Success = false, Detail = "process did not start" };
            Interlocked.Increment(ref probeRuns);
            ChildProcessJob.Assign(process);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                try { process.Kill(true); } catch (Exception) { }
                try { process.WaitForExit(3000); } catch (Exception) { }
                Observe(output, error);
                return new StartupProbeResult { Success = false, Detail = "startup probe timed out" };
            }
            if (!Task.WaitAll(new Task[] { output, error }, 3000))
            {
                Observe(output, error);
                return new StartupProbeResult { Success = false, Detail = "startup probe output timed out" };
            }
            string stdout = output.Result;
            string stderr = error.Result;
            if (process.ExitCode != 0)
                return new StartupProbeResult
                {
                    Success = false,
                    Detail = "startup probe exit code " + process.ExitCode + " " + Trim(stderr + " " + stdout)
                };
            return new StartupProbeResult { Success = true, Detail = "startup probe OK" };
        }
        catch (Exception ex)
        {
            return new StartupProbeResult { Success = false, Detail = ex.GetType().Name + ": " + ex.Message };
        }
    }

    static void Observe(params Task[] tasks)
    {
        _ = Task.WhenAll(tasks).ContinueWith(t => _ = t.Exception,
            TaskContinuationOptions.OnlyOnFaulted);
    }

    static string Trim(string text)
    {
        string value = (text ?? "").Trim().Replace('\r', ' ').Replace('\n', ' ');
        return value.Length <= 200 ? value : value[..200];
    }

    static void LogSelection(ChdmanSelection selection)
    {
        string line = "CPU: " + cpu.Describe() + " | " + selection.LogLine();
        if (line == lastLoggedSelection) return;
        lastLoggedSelection = line;
        CrashReporter.Write(line);
    }

    public static string ChdV4CompatibilityLogLine()
    {
        var result = ChdmanSelector.EvaluateChdV4(cpu);
        return "CHD v4 wrapper compatibility: " + (result.Compatible ? "compatible" : "incompatible")
            + " | " + result.Reason;
    }

    public static void RequireChdV4Compatible() => RequireChdV4Compatible(cpu);

    // Overload used by the selection self-test to exercise the actual guard on simulated CPUs.
    public static void RequireChdV4Compatible(CpuFacts cpuForCheck)
    {
        var result = ChdmanSelector.EvaluateChdV4(cpuForCheck);
        if (result.Compatible) return;
        CrashReporter.Write("CHD v4 wrapper blocked on this CPU: " + result.Reason
            + " | CPU: " + cpuForCheck.Describe());
        throw new PlatformNotSupportedException(result.Reason + ". Current CPU: " + cpuForCheck.Describe()
            + ". The bundled CHD v4 wrapper requires a Windows x64 process.");
    }

    public static string ResolveExecutable(string name)
    {
        var snapshot = Current;
        if (string.IsNullOrEmpty(snapshot.Tools) || snapshot.Selection == null)
            throw new IOException("Bundled tools have not been staged.");
        if (String.Equals(name, "chdman.exe", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(snapshot.Tools, snapshot.Selection.FileName);
        return Path.Combine(snapshot.Tools, name);
    }

    public static string ActiveExecutablePath => ResolveExecutable("chdman.exe");

    static string FileHashCached(string path)
    {
        string full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) throw new FileNotFoundException("File not found.", full);
        long length = info.Length, ticks = info.LastWriteTimeUtc.Ticks;
        if (hashCache.TryGetValue(full, out var cached)
            && cached.Length == length && cached.Ticks == ticks)
            return cached.Hash;
        string hash = FileHashRaw(full);
        hashCache[full] = (length, ticks, hash);
        return hash;
    }

    static string FileHashRaw(string path)
    {
        using var input = File.OpenRead(path);
        long length = input.Length;
        Interlocked.Add(ref hashBytesRead, length);
        return Convert.ToHexString(SHA256.HashData(input));
    }
}
