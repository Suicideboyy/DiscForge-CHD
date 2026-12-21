/// <summary>Serializes background analysis content reads (queue scan and selection
/// probe) to one operation at a time while remaining reentrant for nested helpers.
/// Prevents two analyses of the same file and bounds concurrent disk reads.</summary>
static class AnalysisIoGate
{
    static readonly SemaphoreSlim Gate = new(1, 1);
    static readonly AsyncLocal<int> Depth = new();
    static int active;
    static int maxConcurrent;

    public static int Active => Volatile.Read(ref active);
    public static int MaxConcurrent => Volatile.Read(ref maxConcurrent);

    public static void ResetDiagnostics()
    {
        Interlocked.Exchange(ref maxConcurrent, Volatile.Read(ref active));
    }

    public static T Run<T>(Func<T> action, CancellationToken token = default)
    {
        if (Depth.Value > 0) return action();
        token.ThrowIfCancellationRequested();
        Gate.Wait(token);
        int now = Interlocked.Increment(ref active);
        int seen;
        while (now > (seen = Volatile.Read(ref maxConcurrent)))
            Interlocked.CompareExchange(ref maxConcurrent, now, seen);
        Depth.Value = 1;
        try
        {
            token.ThrowIfCancellationRequested();
            return action();
        }
        finally
        {
            Depth.Value = 0;
            Interlocked.Decrement(ref active);
            Gate.Release();
        }
    }

    public static void Run(Action action, CancellationToken token = default)
        => Run(() => { action(); return 0; }, token);
}

/// <summary>Process-local content-read counters used by regression tests and the
/// read-only real-folder validation to prove unchanged entries are not reopened.</summary>
static class AnalysisDiagnostics
{
    static long archiveOpens;
    static long discHeaderReads;
    static long chdInfoRuns;
    static long indexReused;
    static long indexAnalyzed;
    static long indexSkippedContentReads;

    public static long ArchiveOpens => Interlocked.Read(ref archiveOpens);
    public static long DiscHeaderReads => Interlocked.Read(ref discHeaderReads);
    public static long ChdInfoRuns => Interlocked.Read(ref chdInfoRuns);
    public static long IndexReused => Interlocked.Read(ref indexReused);
    public static long IndexAnalyzed => Interlocked.Read(ref indexAnalyzed);
    public static long ContentReads => ArchiveOpens + DiscHeaderReads + ChdInfoRuns;

    public static void Reset()
    {
        Interlocked.Exchange(ref archiveOpens, 0);
        Interlocked.Exchange(ref discHeaderReads, 0);
        Interlocked.Exchange(ref chdInfoRuns, 0);
        Interlocked.Exchange(ref indexReused, 0);
        Interlocked.Exchange(ref indexAnalyzed, 0);
        Interlocked.Exchange(ref indexSkippedContentReads, 0);
        AnalysisIoGate.ResetDiagnostics();
    }

    public static void ArchiveOpened() => Interlocked.Increment(ref archiveOpens);
    public static void DiscHeaderRead() => Interlocked.Increment(ref discHeaderReads);
    public static void ChdInfoRun() => Interlocked.Increment(ref chdInfoRuns);
    public static void Reused() => Interlocked.Increment(ref indexReused);
    public static void Analyzed() => Interlocked.Increment(ref indexAnalyzed);
    public static void SkippedContentRead() => Interlocked.Increment(ref indexSkippedContentReads);

    public static Dictionary<string, object> Snapshot() => new()
    {
        ["archiveOpens"] = ArchiveOpens,
        ["discHeaderReads"] = DiscHeaderReads,
        ["chdInfoRuns"] = ChdInfoRuns,
        ["indexReused"] = IndexReused,
        ["indexAnalyzed"] = IndexAnalyzed,
        ["contentReads"] = ContentReads,
        ["maxConcurrentIo"] = AnalysisIoGate.MaxConcurrent
    };
}
