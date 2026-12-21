
static class Engine
{
    public static string StopFile;
    static readonly object cancelLock = new();
    static readonly object stopLock = new();
    static CancellationTokenSource cancellation;
    static bool pausePending;
    static bool pauseSignaled;
    static bool runActive;
    static bool stopFileSignaled;
    static int activeRuns;
    static long stopFileWrites;
    internal static long StopFileWrites => Interlocked.Read(ref stopFileWrites);

    public static CancellationToken Token
    {
        get
        {
            lock (cancelLock) return cancellation?.Token ?? CancellationToken.None;
        }
    }

    /// <summary>True after Pause/Stop-to-file was requested, even if the stop file
    /// could not be written (the in-process flag guarantees the pause).</summary>
    public static bool PauseRequested
    {
        get
        {
            lock (stopLock)
            {
                if (pauseSignaled) return true;
                string file = StopFile;
                if (string.IsNullOrEmpty(file)) return false;
                try { return File.Exists(file); } catch (Exception) { return false; }
            }
        }
    }

    // Cancellation callbacks are lightweight (signal tasks/CTS only); this stays
    // safe to call from the UI thread. Heavy process termination runs on workers.
    public static void CancelNow()
    {
        CancellationTokenSource target;
        lock (cancelLock) target = cancellation;
        if (target == null) return;
        try { target.Cancel(); }
        catch (ObjectDisposedException) { }
        catch (Exception) { }
    }

    // Called by the UI immediately before scheduling Engine.Run so an early Stop
    // Now/close always has a live CTS even before the worker task starts.
    public static void PrepareRun()
    {
        if (Volatile.Read(ref activeRuns) != 0)
            throw new InvalidOperationException("A conversion is already running.");
        lock (cancelLock)
        {
            try { cancellation?.Cancel(); } catch (Exception) { }
            try { cancellation?.Dispose(); } catch (Exception) { }
            cancellation = new CancellationTokenSource();
        }
        lock (stopLock)
        {
            pausePending = false;
            pauseSignaled = false;
            stopFileSignaled = false;
            runActive = true;
        }
    }

    public static void FinishPreparedRun()
    {
        lock (stopLock)
        {
            runActive = false;
            pausePending = false;
            pauseSignaled = false;
            stopFileSignaled = false;
        }
    }

    public static void RequestPause()
    {
        lock (stopLock)
        {
            if (!runActive) return;
            if (string.IsNullOrEmpty(StopFile)) { pausePending = true; return; }
            if (stopFileSignaled && pauseSignaled) return;
            try
            {
                File.WriteAllText(StopFile, "");
                stopFileSignaled = true;
                pauseSignaled = true;
                Interlocked.Increment(ref stopFileWrites);
            }
            catch (IOException ex)
            {
                pauseSignaled = true;
                CrashReporter.Write("Warning: pause stop-file write failed: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                pauseSignaled = true;
                CrashReporter.Write("Warning: pause stop-file write failed: " + ex.Message);
            }
        }
    }

    public static void ThrowIfCancelled() => Token.ThrowIfCancellationRequested();

    // Prevents concurrent runs on one input folder and releases the stop request on exit.
    public static async Task<int> Run(EncoderSettings settings, Action<string> report)
    {
        if (Interlocked.CompareExchange(ref activeRuns, 1, 0) != 0)
            throw new InvalidOperationException("A conversion is already running.");
        try
        {
            CancellationTokenSource own;
            lock (cancelLock)
            {
                own = cancellation;
                if (own == null)
                {
                    own = new CancellationTokenSource();
                    cancellation = own;
                }
            }
            try
            {
                if (own.IsCancellationRequested) return 2;
                settings.Validate();
                // Re-apply the run's validated choice before the session opens any archive.
                long appliedLimit = ExtractionMemoryPolicy.ApplyAtStartup(settings.ExtractionLimitMiB);
                BundledTools.Stage(settings);
                if (own.IsCancellationRequested) return 2;
                report(ConfigurationLog.BuildGlobal(settings, appliedLimit, BundledTools.Selection));
                string tempRoot = string.IsNullOrWhiteSpace(settings.Input)
                    ? Path.GetDirectoryName(Path.GetFullPath(settings.QueueFiles[0])) ?? ""
                    : settings.Input;
                Directory.CreateDirectory(tempRoot);
                Directory.CreateDirectory(settings.Output);
                string temp = Path.Combine(tempRoot, "temp");
                Directory.CreateDirectory(temp);
                FileSystemPaths.EnsureNoLinks(temp);
                string lockFile = Path.Combine(temp, "optimizer-app.lock");
                FileSystemPaths.EnsureNoLinks(lockFile);
                using (var guard = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                    FileShare.None))
                {
                    FileSystemPaths.CleanupStaleWorkDirectories(temp);
                    lock (stopLock)
                    {
                        StopFile = Path.Combine(BundledTools.Tools, "stop-" + Guid.NewGuid().ToString("N"));
                        pauseSignaled = false;
                        stopFileSignaled = false;
                        if (pausePending)
                        {
                            pausePending = false;
                            pauseSignaled = true;
                            try
                            {
                                File.WriteAllText(StopFile, "");
                                stopFileSignaled = true;
                                Interlocked.Increment(ref stopFileWrites);
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                CrashReporter.Write("Warning: pause stop-file write failed: " + ex.Message);
                            }
                        }
                    }
                    using var session = new ConversionSession(settings, report, temp);
                    return await session.Run().ConfigureAwait(false);
                }
            }
            finally
            {
                lock (cancelLock)
                {
                    if (ReferenceEquals(cancellation, own)) cancellation = null;
                }
                try { own.Dispose(); } catch (Exception) { }
                lock (stopLock)
                {
                    if (!string.IsNullOrEmpty(StopFile) && File.Exists(StopFile))
                    {
                        try { File.Delete(StopFile); } catch (Exception) { }
                    }
                    StopFile = null;
                    pausePending = false;
                    pauseSignaled = false;
                    stopFileSignaled = false;
                    runActive = false;
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref activeRuns, 0);
        }
    }
}
