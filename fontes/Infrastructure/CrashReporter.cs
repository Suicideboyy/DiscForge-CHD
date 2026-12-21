
// Keeps bounded application diagnostics outside the game library.
static class CrashReporter
{
    static readonly object Gate = new();
    static readonly string Root = Path.Combine(AppPaths.UserData, "logs");
    static readonly string Session = Path.Combine(Root,
        "session-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-"
        + Guid.NewGuid().ToString("N")[..8] + ".log");
    const long MaxSessionBytes = 2_000_000;
    static int initialized;
    static StreamWriter writer;
    static long sessionBytes;
    static long prunePasses;
    static long openCount;

    internal static long PrunePasses => Interlocked.Read(ref prunePasses);
    internal static long OpenCount => Interlocked.Read(ref openCount);
    internal static void ResetDiagnostics()
    {
        Interlocked.Exchange(ref prunePasses, 0);
        Interlocked.Exchange(ref openCount, 0);
    }

    public static string LogDirectory => Root;

    public static void Initialize()
    {
        if (Interlocked.Exchange(ref initialized, 1) != 0) return;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Record(args.ExceptionObject as Exception ?? new Exception("Unknown fatal error"),
                "AppDomain.UnhandledException");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Record(args.Exception, "TaskScheduler.UnobservedTaskException");
            args.SetObserved();
        };
        Write("START " + AppInfo.DisplayName + " | Windows " + Environment.OSVersion.Version);
    }

    public static void Record(Exception exception, string context) =>
        Write("CRASH " + context + Environment.NewLine + exception);

    public static void Write(string message)
    {
        try
        {
            string line = DateTime.UtcNow.ToString("O") + " " + message;
            if (line.Length > 32768) line = line[..32768] + " [truncated]";
            int bytes = Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
            lock (Gate)
            {
                // Keep one shared writer open for the process lifetime; the previous
                // implementation reopened the file, re-enumerated and re-sorted the
                // session directory on every conversion log line.
                if (writer == null)
                {
                    Directory.CreateDirectory(Root);
                    PruneOldSessionsOnce();
                    var stream = new FileStream(Session, FileMode.Append, FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete, 8192, FileOptions.SequentialScan);
                    writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: false)
                    {
                        AutoFlush = true
                    };
                    Interlocked.Increment(ref openCount);
                    try { sessionBytes = stream.Length; } catch (Exception) { sessionBytes = 0; }
                }
                if (sessionBytes > MaxSessionBytes) return;
                try
                {
                    writer.WriteLine(line);
                    sessionBytes += bytes;
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException
                    or UnauthorizedAccessException)
                {
                    // Reopen on the next write instead of leaving a broken handle.
                    try { writer.Dispose(); } catch (Exception) { }
                    writer = null;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static void PruneOldSessionsOnce()
    {
        try
        {
            foreach (string old in Directory.GetFiles(Root, "session-*.log")
                .Where(f => !string.Equals(Path.GetFullPath(f), Session, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc).Skip(4))
                File.Delete(old);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Interlocked.Increment(ref prunePasses);
    }
}
