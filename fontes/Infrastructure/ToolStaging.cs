
/// <summary>
/// Maps native-tool paths into an ASCII-only temporary workspace when Windows
/// ANSI file APIs in MAME tools cannot handle Unicode or very long paths.
/// Never relies on 8.3 short names and never changes global Windows settings.
/// </summary>
sealed class StagedInvocation : IDisposable
{
    static readonly Regex CueFilePattern = new(
        @"(?im)^(?<indent>[ \t]*)FILE[ \t]+(?:""(?<quoted>[^""]+)""|(?<plain>\S+))[ \t]+(?<type>\S+)(?<eol>\r?\n|$)",
        RegexOptions.CultureInvariant);

    sealed class OutputMap
    {
        public string Original = "";
        public string Staged = "";
        public string Kind = "file";
    }

    readonly string workspace;
    readonly string asciiRoot;
    readonly Dictionary<string, string> inputMap = new(StringComparer.OrdinalIgnoreCase);
    readonly List<OutputMap> outputMap = new();
    readonly FileStream lockStream;
    string activeWorkspace;

    public string[] Arguments { get; }
    public string WorkingDirectory { get; }
    public bool IsStaged => !String.IsNullOrEmpty(workspace);

    StagedInvocation(string[] arguments, string workingDirectory)
    {
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
    }

    StagedInvocation(string[] arguments, string workingDirectory, string workspace, string asciiRoot,
        Dictionary<string, string> inputs, List<OutputMap> outputs, FileStream lockStream)
    {
        Arguments = arguments;
        WorkingDirectory = workspace;
        this.workspace = workspace;
        this.asciiRoot = asciiRoot;
        this.lockStream = lockStream;
        activeWorkspace = workspace;
        inputMap = inputs;
        outputMap = outputs;
    }

    public static StagedInvocation Prepare(string toolName, string[] args, string workingDirectory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool isV4 = String.Equals(Path.GetFileName(toolName), "chd-v4.exe", StringComparison.OrdinalIgnoreCase);
        string command = !isV4 && args.Length > 0 ? args[0].ToLowerInvariant() : "chd-v4";
        var inputRefs = new List<(int Index, string Path)>();
        var outputRefs = new List<(int Index, string Path, string Kind)>();

        if (isV4)
        {
            if (args.Length >= 1) inputRefs.Add((0, args[0]));
            if (args.Length >= 2) outputRefs.Add((1, args[1], "file"));
        }
        else
        {
            for (int i = 0; i < args.Length; i++)
            {
                string token = args[i];
                if ((token is "-i" or "--input") && i + 1 < args.Length)
                    inputRefs.Add((i + 1, args[i + 1]));
                else if ((token is "-o" or "--output") && i + 1 < args.Length)
                    outputRefs.Add((i + 1, args[i + 1], "file"));
                else if ((token is "-ob" or "--outputbin") && i + 1 < args.Length)
                    outputRefs.Add((i + 1, args[i + 1], "bin"));
            }
            // extractcd has a CUE output (-o) and BIN output (-ob).
            if (String.Equals(command, "extractcd", StringComparison.Ordinal))
            {
                for (int i = 0; i < outputRefs.Count; i++)
                {
                    if (outputRefs[i].Kind == "file") outputRefs[i] = (outputRefs[i].Index, outputRefs[i].Path, "cue");
                }
            }
        }

        bool needsStaging = NeedsPath(workingDirectory);
        foreach (var item in inputRefs)
        {
            string path = item.Path;
            needsStaging |= NeedsPath(path);
            if (!needsStaging && command == "createcd" && IsCue(path))
                needsStaging |= CueNeedsStaging(path);
        }
        foreach (var item in outputRefs)
            needsStaging |= NeedsPath(item.Path);

        if (!needsStaging)
            return new StagedInvocation(args, workingDirectory);

        string asciiRoot = ResolveAsciiRoot(out _);
        CleanupOrphans(asciiRoot);
        string workspace = CreatePrivateWorkspace(asciiRoot, out FileStream lockStream);
        try
        {
            string inputDir = Path.Combine(workspace, "in");
            string outputDir = Path.Combine(workspace, "out");
            Directory.CreateDirectory(inputDir);
            Directory.CreateDirectory(outputDir);

            var newArgs = (string[])args.Clone();
            var inputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var stagedInputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int inputIndex = 0;
            foreach (var (index, path) in inputRefs)
            {
                string staged = StageInput(path, inputDir, command, stagedInputNames, ++inputIndex,
                    cancellationToken);
                inputs[path] = staged;
                newArgs[index] = staged;
            }

            var outputs = new List<OutputMap>();
            var usedOutputNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int outputIndex = 0;
            foreach (var (index, path, kind) in outputRefs)
            {
                string staged = MapOutput(path, outputDir, kind, usedOutputNames, ++outputIndex);
                outputs.Add(new OutputMap { Original = path, Staged = staged, Kind = kind });
                newArgs[index] = staged;
            }
            if (!HasForce(args))
            {
                foreach (var item in outputs)
                    if (File.Exists(item.Original))
                        throw new IOException("Output already exists: " + item.Original);
            }

            return new StagedInvocation(newArgs, workspace, workspace, asciiRoot, inputs, outputs, lockStream);
        }
        catch
        {
            try { lockStream.Dispose(); } catch (Exception) { }
            try { FileSystemPaths.DeleteWorkDirectory(workspace, asciiRoot); } catch (Exception) { }
            throw;
        }
    }

    static bool IsAscii(string value)
    {
        foreach (char c in value)
            if (c > 0x7F) return false;
        return true;
    }

    static bool NeedsPath(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) return false;
        string full = Path.GetFullPath(path);
        return !IsAscii(full) || full.Length > 200;
    }

    static bool IsCue(string path) =>
        String.Equals(Path.GetExtension(path), ".cue", StringComparison.OrdinalIgnoreCase);

    static bool HasForce(string[] args) => args.Any(a => a is "-f" or "--force");

    static bool CueNeedsStaging(string cuePath)
    {
        if (!File.Exists(cuePath)) return false;
        try
        {
            string text = File.ReadAllText(cuePath);
            string dir = Path.GetDirectoryName(Path.GetFullPath(cuePath)) ?? "";
            foreach (Match m in CueFilePattern.Matches(text))
            {
                string relative = m.Groups["quoted"].Success ? m.Groups["quoted"].Value : m.Groups["plain"].Value;
                if (Path.IsPathRooted(relative) || relative.Contains(':')) return true;
                string full = Path.GetFullPath(Path.Combine(dir, relative));
                if (NeedsPath(full) || !IsAscii(relative)) return true;
            }
            return !IsAscii(text);
        }
        catch (Exception)
        {
            return false;
        }
    }

    static string ResolveAsciiRoot(out string rootKind)
    {
        var candidates = new List<(string Path, string Kind)>();
        void AddCandidate(string kind, string basePath, params string[] parts)
        {
            if (String.IsNullOrWhiteSpace(basePath)) return;
            string path = basePath;
            foreach (string part in parts) path = Path.Combine(path, part);
            candidates.Add((path, kind));
        }
        AddCandidate("temp", Path.GetTempPath(), "DiscForgeCHD", "stage");
        AddCandidate("programdata", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DiscForgeCHD", "stage");
        AddCandidate("public-documents", Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), "DiscForgeCHD-staging");
        AddCandidate("public", Environment.GetEnvironmentVariable("PUBLIC"), "DiscForgeCHD-staging");

        foreach (var (candidate, kind) in candidates)
        {
            try
            {
                if (!IsAscii(candidate)) continue;
                Directory.CreateDirectory(candidate);
                FileSystemPaths.EnsureNoLinks(candidate);
                string probe = Path.Combine(candidate, "probe-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                rootKind = kind;
                return candidate;
            }
            catch (Exception)
            {
                // Try the next writable ASCII-only root.
            }
        }
        throw new IOException("No writable ASCII-safe temporary folder is available for native CHD tools. "
            + "The original files were preserved.");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)] public bool bInheritHandle;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateDirectoryW(string lpPathName, ref SECURITY_ATTRIBUTES lpSecurityAttributes);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision,
        out IntPtr securityDescriptor, out uint size);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool GetTokenInformation(IntPtr token, int informationClass, IntPtr information,
        int length, out int returnLength);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr stringSid);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    static string currentUserSid;

    static string CurrentUserSid()
    {
        if (!String.IsNullOrEmpty(currentUserSid)) return currentUserSid;
        IntPtr token = IntPtr.Zero, buffer = IntPtr.Zero, sidText = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out token))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            int needed = 0;
            GetTokenInformation(token, 1, IntPtr.Zero, 0, out needed);
            if (needed <= 0) throw new IOException("Unable to size current-user token information.");
            buffer = Marshal.AllocHGlobal(needed);
            if (!GetTokenInformation(token, 1, buffer, needed, out needed))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            IntPtr sid = Marshal.ReadIntPtr(buffer);
            if (!ConvertSidToStringSidW(sid, out sidText))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            currentUserSid = Marshal.PtrToStringUni(sidText)
                ?? throw new IOException("Unable to read current-user SID.");
            return currentUserSid;
        }
        finally
        {
            if (sidText != IntPtr.Zero) LocalFree(sidText);
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }

    static string CreatePrivateWorkspace(string asciiRoot, out FileStream lockStream)
    {
        string workspace = Path.Combine(asciiRoot, "s" + Guid.NewGuid().ToString("N")[..12]);
        string sid = CurrentUserSid();
        string sddl = "D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;" + sid + ")";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out IntPtr descriptor, out _))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var attributes = new SECURITY_ATTRIBUTES
            {
                nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                lpSecurityDescriptor = descriptor,
                bInheritHandle = false
            };
            if (!CreateDirectoryW(workspace, ref attributes))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            LocalFree(descriptor);
        }
        FileSystemPaths.EnsureNoLinks(workspace);
        try
        {
            // Exclusive lock marks a live workspace; stale unlocked workspaces can be recovered.
            lockStream = new FileStream(Path.Combine(workspace, "workspace.lock"), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.WriteThrough);
            return workspace;
        }
        catch
        {
            try { FileSystemPaths.DeleteWorkDirectory(workspace, asciiRoot); } catch (Exception) { }
            throw;
        }
    }

    static void CleanupOrphans(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            foreach (string directory in Directory.GetDirectories(root))
            {
                try
                {
                    string name = Path.GetFileName(directory);
                    if (!Regex.IsMatch(name, "^s[0-9a-f]{12}$")) continue;
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                    FileSystemPaths.EnsureNoLinks(directory);
                    if (Directory.GetLastWriteTimeUtc(directory) > DateTime.UtcNow - TimeSpan.FromHours(1)) continue;
                    string lockFile = Path.Combine(directory, "workspace.lock");
                    bool inUse = false;
                    if (File.Exists(lockFile))
                    {
                        try
                        {
                            using var probe = new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                        }
                        catch (IOException) { inUse = true; }
                        catch (UnauthorizedAccessException) { inUse = true; }
                    }
                    if (inUse) continue;
                    FileSystemPaths.DeleteWorkDirectory(directory, root);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    internal sealed class WorkspaceLease : IDisposable
    {
        readonly string root;
        readonly string workspace;
        readonly FileStream lockStream;
        public string Root => root;
        public string Workspace => workspace;
        public WorkspaceLease(string root, string workspace, FileStream lockStream)
        {
            this.root = root; this.workspace = workspace; this.lockStream = lockStream;
        }
        public void Dispose()
        {
            try { lockStream.Dispose(); } catch (Exception) { }
            try { FileSystemPaths.DeleteWorkDirectory(workspace, root); } catch (Exception) { }
        }
    }

    internal static WorkspaceLease CreateHeldTestWorkspace(out string rootKind)
    {
        string root = ResolveAsciiRoot(out rootKind);
        CleanupOrphans(root);
        string workspace = CreatePrivateWorkspace(root, out FileStream lockStream);
        return new WorkspaceLease(root, workspace, lockStream);
    }

    static string SafeExtension(string original)
    {
        string ext = Path.GetExtension(original);
        if (String.IsNullOrEmpty(ext) || ext.Length > 12 || !IsAscii(ext)) return ".bin";
        foreach (char c in ext)
            if (!(Char.IsLetterOrDigit(c) || c == '.')) return ".bin";
        return ext.ToLowerInvariant();
    }

    static void CopyCancellable(string source, string destination, bool overwrite,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            131072, FileOptions.SequentialScan);
        using var output = new FileStream(destination, overwrite ? FileMode.Create : FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 131072, FileOptions.SequentialScan);
        byte[] buffer = new byte[131072];
        long written = 0;
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Write(buffer, 0, count);
            written += count;
        }
        if (written != input.Length)
            throw new IOException("Copied file size mismatch: " + Path.GetFileName(source));
    }

    static string StageInput(string originalPath, string inputDir, string command,
        HashSet<string> usedNames, int index, CancellationToken cancellationToken)
    {
        string full = Path.GetFullPath(originalPath);
        if (!File.Exists(full))
            throw new IOException("Input file not found: " + originalPath);
        FileSystemPaths.EnsureNoLinks(full);

        if (command == "createcd" && IsCue(full))
        {
            string text = File.ReadAllText(full);
            string cueDir = Path.GetDirectoryName(full) ?? "";
            var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string rewritten = CueFilePattern.Replace(text, match =>
            {
                string indent = match.Groups["indent"].Value;
                string relative = match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["plain"].Value;
                if (Path.IsPathRooted(relative) || relative.Contains(':'))
                    throw new IOException("Absolute CUE references are not supported.");
                string source = Path.GetFullPath(Path.Combine(cueDir, relative));
                FileSystemPaths.EnsureNoLinks(source);
                if (!File.Exists(source))
                    throw new IOException("Missing track referenced by CUE: " + relative);
                if (!copies.TryGetValue(source, out string stagedName))
                {
                    stagedName = "track" + copies.Count.ToString("D3") + SafeExtension(source);
                    string stagedPath = Path.Combine(inputDir, stagedName);
                    CopyCancellable(source, stagedPath, false, cancellationToken);
                    if (new FileInfo(stagedPath).Length != new FileInfo(source).Length)
                        throw new IOException("Staged track size mismatch: " + relative);
                    copies[source] = stagedName;
                }
                return indent + "FILE \"" + stagedName + "\" " + match.Groups["type"].Value
                    + match.Groups["eol"].Value;
            });
            string cueName = "input.cue";
            if (usedNames.Contains(cueName)) cueName = "input" + index + ".cue";
            string stagedCue = Path.Combine(inputDir, cueName);
            File.WriteAllText(stagedCue, rewritten, new UTF8Encoding(false));
            usedNames.Add(cueName);
            return stagedCue;
        }

        string name = "input" + index + SafeExtension(full);
        while (usedNames.Contains(name)) name = "input" + index + "_" + Guid.NewGuid().ToString("N")[..4] + SafeExtension(full);
        string staged = Path.Combine(inputDir, name);
        CopyCancellable(full, staged, false, cancellationToken);
        if (new FileInfo(staged).Length != new FileInfo(full).Length)
            throw new IOException("Staged input size mismatch: " + originalPath);
        usedNames.Add(name);
        return staged;
    }

    static string MapOutput(string originalPath, string outputDir, string kind,
        HashSet<string> usedNames, int index)
    {
        string full = Path.GetFullPath(originalPath);
        string name = Path.GetFileName(full);
        bool safeName = !String.IsNullOrWhiteSpace(name) && IsAscii(name) && name.Length <= 120
            && name.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) < 0;
        if (!safeName) name = "output" + index + SafeExtension(full);
        if (kind == "cue" && !safeName) name = "output" + index + ".cue";
        if (kind == "bin" && !safeName) name = "output" + index + ".bin";
        if (usedNames.Contains(name))
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            name = stem + "-" + index + ext;
        }
        usedNames.Add(name);
        return Path.Combine(outputDir, name);
    }

    public string RestorePaths(string text)
    {
        if (String.IsNullOrEmpty(text) || !IsStaged) return text;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (original, staged) in inputMap)
            if (!String.IsNullOrEmpty(staged)) map[staged] = original;
        foreach (var item in outputMap)
            if (!String.IsNullOrEmpty(item.Staged)) map[item.Staged] = item.Original;
        if (map.Count == 0) return text;
        // One pass with longest staged paths first prevents a shorter staged path
        // from corrupting a longer staged path that shares its prefix.
        string pattern = string.Join("|", map.Keys
            .OrderByDescending(key => key.Length)
            .Select(Regex.Escape));
        return Regex.Replace(text, pattern, match =>
            map.TryGetValue(match.Value, out string value) ? value : match.Value,
            RegexOptions.IgnoreCase);
    }

    public void Commit(CancellationToken cancellationToken = default)
    {
        if (!IsStaged || outputMap.Count == 0) return;
        cancellationToken.ThrowIfCancellationRequested();
        string testFault = Environment.GetEnvironmentVariable("CHDOPT_TEST_FAULT");
        if (String.Equals(testFault, "disk-full", StringComparison.OrdinalIgnoreCase))
            throw new IOException("There is not enough space on the disk. (controlled test simulation)",
                new System.ComponentModel.Win32Exception(0x70));
        if (String.Equals(testFault, "write-failure", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Simulated write failure while publishing staged output.");
        var bin = outputMap.FirstOrDefault(o => o.Kind == "bin");
        var cue = outputMap.FirstOrDefault(o => o.Kind == "cue");
        if (cue != null && bin != null && File.Exists(cue.Staged))
            RewriteOutputCue(cue, bin);

        var pending = new List<(string Temp, string Destination)>();
        try
        {
            // Validate every destination (including reparse-point ancestors) before
            // creating or copying any temporary output file outside the workspace.
            var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in outputMap)
            {
                if (!File.Exists(item.Staged))
                    throw new IOException("Native tool did not create expected output: " + Path.GetFileName(item.Original));
                if (!destinations.Add(Path.GetFullPath(item.Original)))
                    throw new IOException("Two staged outputs map to the same destination: "
                        + Path.GetFileName(item.Original));
                FileSystemPaths.EnsureNoLinks(item.Original);
                string destinationDir = Path.GetDirectoryName(item.Original) ?? "";
                if (destinationDir.Length == 0)
                    throw new IOException("Output destination has no folder: " + item.Original);
                Directory.CreateDirectory(destinationDir);
                FileSystemPaths.EnsureNoLinks(item.Original);
            }
            foreach (var item in outputMap)
            {
                string temp = item.Original + ".discforge-" + Guid.NewGuid().ToString("N")[..8] + ".tmp";
                try
                {
                    CopyCancellable(item.Staged, temp, false, cancellationToken);
                    if (!Hash(temp, cancellationToken).Equals(Hash(item.Staged, cancellationToken),
                        StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Staged output verification failed for " + Path.GetFileName(item.Original));
                    pending.Add((temp, item.Original));
                }
                catch
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
                    throw;
                }
            }
            // Once every pending temp is verified, publish the whole output set as
            // one critical section; cancellation is checked before publishing and
            // must not split a multi-file output (for example CUE without BIN).
            cancellationToken.ThrowIfCancellationRequested();
            var moved = new List<(string Destination, string Backup)>();
            try
            {
                foreach (var (temp, destination) in pending)
                {
                    FileSystemPaths.EnsureNoLinks(destination);
                    string backup = null;
                    if (File.Exists(destination))
                    {
                        backup = destination + ".discforge-bak-" + Guid.NewGuid().ToString("N")[..8] + ".tmp";
                        File.Move(destination, backup);
                    }
                    try
                    {
                        File.Move(temp, destination, true);
                    }
                    catch
                    {
                        if (backup != null && !File.Exists(destination))
                        {
                            try { File.Move(backup, destination, true); }
                            catch (Exception ex) { CrashReporter.Write("Staging rollback restore: " + ex.Message); }
                        }
                        throw;
                    }
                    moved.Add((destination, backup));
                }
                foreach (var (_, backup) in moved)
                {
                    if (backup != null)
                    {
                        try { if (File.Exists(backup)) File.Delete(backup); }
                        catch (Exception ex) { CrashReporter.Write("Staging backup cleanup: " + ex.Message); }
                    }
                }
                pending.Clear();
            }
            catch
            {
                for (int i = moved.Count - 1; i >= 0; i--)
                {
                    var (destination, backup) = moved[i];
                    try { if (File.Exists(destination)) File.Delete(destination); }
                    catch (Exception ex) { CrashReporter.Write("Staging rollback delete: " + ex.Message); }
                    try
                    {
                        if (backup != null && File.Exists(backup))
                            File.Move(backup, destination, true);
                    }
                    catch (Exception ex) { CrashReporter.Write("Staging rollback move: " + ex.Message); }
                }
                throw;
            }
        }
        catch
        {
            foreach (var (temp, _) in pending)
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            }
            throw;
        }
    }

    static void RewriteOutputCue(OutputMap cue, OutputMap bin)
    {
        string originalCueDir = Path.GetDirectoryName(Path.GetFullPath(cue.Original)) ?? "";
        string relative = Path.GetRelativePath(originalCueDir, Path.GetFullPath(bin.Original));
        string text = File.ReadAllText(cue.Staged);
        string replaced = CueFilePattern.Replace(text, match =>
            match.Groups["indent"].Value + "FILE \"" + relative + "\" "
            + match.Groups["type"].Value + match.Groups["eol"].Value);
        File.WriteAllText(cue.Staged, replaced, new UTF8Encoding(false));
    }

    static string Hash(string path, CancellationToken cancellationToken = default)
    {
        using var stream = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        int count;
        while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public void Dispose()
    {
        if (!IsStaged || String.IsNullOrEmpty(activeWorkspace)) return;
        activeWorkspace = null;
        try { lockStream?.Dispose(); } catch (Exception) { }
        try
        {
            FileSystemPaths.DeleteWorkDirectory(workspace, asciiRoot);
        }
        catch (Exception ex)
        {
            CrashReporter.Write("Warning: staging cleanup: " + ex.Message);
        }
    }
}
