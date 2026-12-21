using System.Collections.Concurrent;

/// <summary>
/// Thread-safe operational log with a complete file record and bounded in-memory
/// buffer for the UI. File writes happen on a dedicated background writer so
/// engine bursts never block the UI thread; the panel polls on a timer.
/// </summary>
sealed class ActivityLog : IDisposable
{
    public const int RingCapacity = 10000;
    public const int VisibleCapacity = 600;
    sealed class WriteItem
    {
        public long Sequence;
        public string Line = "";
    }

    readonly object gate = new();
    readonly Queue<ActivityEntry> ring = new();
    readonly ConcurrentQueue<WriteItem> pending = new();
    readonly AutoResetEvent signal = new(false);
    readonly string directory;
    readonly StreamWriter writer;
    readonly Thread writerThread;
    long sequence;
    long writtenSequence;
    volatile bool stopping;
    volatile bool writerFailed;
    volatile string writerError = "";
    bool closedWriter;
    string filePath = "";

    ActivityEntry lastEntry;
    int suppressedDuplicates;

    /// <summary>Raised after a new entry is appended to the ring (duplicates excluded).
    /// UI listeners coalesce refreshes through the dispatcher instead of polling.</summary>
    public event Action EntryAdded;

    public ActivityLog(string directory = null)
    {
        this.directory = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(AppPaths.UserData, "logs") : directory;
        try
        {
            Directory.CreateDirectory(this.directory);
            filePath = Path.Combine(this.directory, "activity-"
                + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-"
                + Guid.NewGuid().ToString("N")[..8] + ".log");
            var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: false);
            writerThread = new Thread(WriterLoop)
            {
                IsBackground = true, Name = "DiscForgeActivityLogWriter", Priority = ThreadPriority.BelowNormal
            };
            writerThread.Start();
        }
        catch (Exception ex)
        {
            filePath = "";
            writer = null;
            writerThread = null;
            writerError = ex.Message;
            writerFailed = true;
        }
    }

    public string FilePath { get { lock (gate) return filePath; } }
    public long LastSequence { get { lock (gate) return sequence; } }
    public int Count { get { lock (gate) return ring.Count; } }
    public int SuppressedDuplicates { get { lock (gate) return suppressedDuplicates; } }
    public bool WriterFailed => writerFailed;
    public string WriterError => writerError ?? "";

    public ActivityEntry Add(string text, LogSeverity? severity = null, string context = "",
        string stage = null)
    {
        if (text == null) text = "";
        text = text.TrimEnd('\r', '\n');
        if (text.Length == 0) return null;
        if (text.Length > 16000) text = text[..16000] + " [truncated]";
        var entry = new ActivityEntry
        {
            Time = DateTimeOffset.Now,
            Severity = severity ?? Classify(text),
            Text = text,
            Context = context ?? "",
            Raw = text,
            Stage = string.IsNullOrEmpty(stage) ? InferStage(text) : stage
        };
        lock (gate)
        {
            if (lastEntry != null && lastEntry.Text == entry.Text && lastEntry.Context == entry.Context
                && lastEntry.Severity == entry.Severity && (entry.Time - lastEntry.Time).TotalSeconds < 2.0)
            {
                suppressedDuplicates++;
                return lastEntry;
            }
            entry.Sequence = ++sequence;
            lastEntry = entry;
            ring.Enqueue(entry);
            while (ring.Count > RingCapacity) ring.Dequeue();
            if (!closedWriter && !writerFailed && !string.IsNullOrEmpty(filePath))
            {
                pending.Enqueue(new WriteItem { Sequence = entry.Sequence, Line = FormatFileLine(entry) });
                signal.Set();
            }
        }
        try { EntryAdded?.Invoke(); } catch (Exception) { }
        return entry;
    }

    static string FormatFileLine(ActivityEntry entry)
    {
        return entry.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
            + " [" + Tag(entry.Severity) + "]"
            + (entry.Stage.Length > 0 ? " [" + StageTag(entry.Stage) + "]" : "")
            + (entry.Context.Length > 0 ? " [" + entry.Context.Replace('\r', ' ').Replace('\n', ' ') + "]" : "")
            + " " + entry.Text.Replace("\r", " ").Replace("\n", " | ");
    }

    void WriterLoop()
    {
        try
        {
            while (true)
            {
                long last = -1;
                while (pending.TryDequeue(out var item))
                {
                    writer.WriteLine(item.Line);
                    last = item.Sequence;
                }
                if (last >= 0)
                {
                    writer.Flush();
                    Interlocked.Exchange(ref writtenSequence, last);
                }
                if (stopping && pending.IsEmpty) break;
                // Block until Add/Flush/Close signals instead of waking every 150 ms.
                signal.WaitOne();
            }
        }
        catch (IOException ex)
        {
            writerError = ex.Message;
            writerFailed = true;
        }
        catch (ObjectDisposedException ex)
        {
            writerError = ex.Message;
            writerFailed = true;
        }
        catch (Exception ex)
        {
            writerError = ex.Message;
            writerFailed = true;
        }
        finally
        {
            try { writer.Flush(); } catch (Exception) { }
            try { writer.Dispose(); } catch (Exception) { }
        }
    }

    /// <summary>Wait until all queued log lines are written to the complete file log.</summary>
    public bool Flush(int timeoutMs = 3000)
    {
        long target;
        lock (gate) target = sequence;
        if (writerFailed || string.IsNullOrEmpty(filePath) || writerThread == null) return false;
        if (!writerThread.IsAlive && Interlocked.Read(ref writtenSequence) >= target) return true;
        var watch = Stopwatch.StartNew();
        while (!writerFailed && Interlocked.Read(ref writtenSequence) < target && watch.ElapsedMilliseconds < timeoutMs)
        {
            signal.Set();
            Thread.Sleep(2);
        }
        return !writerFailed && Interlocked.Read(ref writtenSequence) >= target;
    }

    public string ReadAllText()
    {
        Flush(1500);
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "";
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception) { return ""; }
    }

    public static string Tag(LogSeverity severity) => severity switch
    {
        LogSeverity.Step => "STEP",
        LogSeverity.Success => "OK",
        LogSeverity.Warning => "WARN",
        LogSeverity.Error => "ERROR",
        _ => "INFO"
    };

    public static readonly string[] StageKeys =
        { "analysis", "extraction", "conversion", "verification", "cover", "cleanup" };

    public static bool UseEventDrivenLog => true;

    public static string StageTag(string stage)
    {
        string key = (stage ?? "").Trim().ToLowerInvariant();
        if (key.Length == 0) return "";
        string english = key switch
        {
            "analysis" => "ANALYSIS",
            "extraction" => "EXTRACTION",
            "conversion" => "CONVERSION",
            "verification" => "VERIFICATION",
            "cover" => "COVER",
            "cleanup" => "CLEANUP",
            _ => ""
        };
        return english.Length == 0 ? "" : Localization.T(english);
    }

    /// <summary>Best-effort stage identification for processing log lines while
    /// preserving the free-form engine report protocol.</summary>
    public static string InferStage(string text)
    {
        string value = (text ?? "").Trim();
        if (value.Length == 0) return "";
        string upper = value.ToUpperInvariant();
        bool Starts(string a, string b = null) =>
            upper.StartsWith(a, StringComparison.Ordinal)
            || (b != null && upper.StartsWith(b, StringComparison.Ordinal));
        bool Has(string a, string b = null) =>
            upper.Contains(a, StringComparison.Ordinal)
            || (b != null && upper.Contains(b, StringComparison.Ordinal));
        if (Has("COVER") && (Starts("LOADING COVER", "CARREGANDO CAPA")
            || Starts("COVER LOADED", "CAPA CARREGADA")
            || Starts("COVER UNAVAILABLE", "CAPA INDISPONÍVEL")
            || Starts("COVER SAVED", "CAPA SALVA")
            || Starts("WARNING: COVER", "AVISO: CAPA")
            || Starts("COVER NOT SAVED", "CAPA NÃO")))
            return "cover";
        if (Starts("CANCELANDO: LIMPANDO", "CANCELING: CLEANING")
            || Starts("CANCELANDO: LIMPEZA", "CANCELING: ENTRY CLEANUP")
            || Starts("CANCELANDO: PRÉ-EXTRAÇÃO", "CANCELING: PRE-EXTRACTION")
            || Starts("CANCELANDO: EXTRAÇÃO INTERROMPIDA", "CANCELING: EXTRACTION STOPPED")
            || Starts("CLOSING:", "FECHANDO:")
            || Starts("ARCHIVE REMOVED", "ARQUIVO REMOVIDO")
            || Has("TEMPORARY CLEANUP", "LIMPEZA DE TEMPORÁRI")
            || Has("LIMPEZA DA ENTRADA", "ENTRY CLEANUP")
            || Has("CLEANING TEMPORARY", "LIMPO TEMPOR")
            || Has("REMOVIDO APÓS", "REMOVED AFTER VERIFICATION"))
            return "cleanup";
        if (Starts("VERIFYING", "VERIFICANDO")) return "verification";
        if (Starts("EXTRACTING", "EXTRAINDO") || Starts("DESCOMPACTANDO")
            || Starts("EARLY IDENTIFICATION", "IDENTIFICAÇÃO ANTECIPADA")
            || Starts("RECONSTRUCTED CUE", "CUE RECONSTRUÍDO"))
            return "extraction";
        if (Starts("COMPRESSING", "COMPRIMINDO") || Starts("ENCODING", "CODIFICANDO")
            || Starts("CONVERTING TO CHD", "CONVERTENDO PARA CHD")
            || Starts("SAVED:", "SALVO:") || Starts("DONE:", "CONCLUÍDO:")
            || Starts("ALREADY EXISTS", "JÁ EXISTENTE")
            || Starts("PROMOTING", "PROMOVENDO")
            || Starts("CONVERSION COMPLETE", "CONVERSÃO CONCLUÍDA")
            || Starts("CONVERSION CANCELLED", "CONVERSÃO CANCELADA")
            || Starts("CANCELING: STOPPING CURRENT", "CANCELANDO: INTERROMPENDO A CONVERSÃO")
            || Starts("RESULT:", "RESULTADO:"))
            return "conversion";
        if (Starts("ANALYZING", "ANALISANDO")
            || Starts("CONSULTING METADATA", "CONSULTANDO METADADOS")
            || Starts("METADATA RESULT", "RESULTADO DOS METADADOS")
            || Starts("LOOKUP CANCELLED", "CONSULTA CANCELADA")
            || Starts("MEDIA IDENTIFICATION", "IDENTIFICAÇÃO DE MÍDIA")
            || Starts("QUEUE ANALYSIS", "ANÁLISE DA FILA")
            || Starts("ANALYSIS ", "ANÁLISE ")
            || Starts("ANALYSES ", "ANÁLISES ")
            || Starts("IDENTIFYING SELECTED", "IDENTIFICANDO ITEM"))
            return "analysis";
        return "";
    }

    public static LogSeverity Classify(string text)
    {
        string value = (text ?? "").Trim();
        string upper = value.ToUpperInvariant();
        if (upper.StartsWith("ERROR:") || upper.StartsWith("ERRO:") || upper.Contains(" ERROR:")
            || upper.StartsWith("ERROR ") || upper.StartsWith("TOOL STDERR:")
            || upper.Contains("FAILED") && upper.Contains("ERROR"))
            return LogSeverity.Error;
        if (upper.StartsWith("WARNING:") || upper.StartsWith("WARN:") || upper.StartsWith("AVISO:")
            || upper.Contains("WARNING:") || upper.StartsWith("STOPPED") || upper.StartsWith("CANCEL")
            || upper.StartsWith("CONVERSION CANCELLED") || upper.StartsWith("CONVERSÃO CANCELADA")
            || upper.StartsWith("PARADO") || upper.StartsWith("CANCELAD") || upper.StartsWith("ALREADY EXISTS")
            || upper.StartsWith("JÁ EXISTENTE") || upper.StartsWith("SKIPPED") || upper.StartsWith("IGNORAD"))
            return LogSeverity.Warning;
        if (upper.StartsWith("SAVED:") || upper.StartsWith("SALVO:") || upper.StartsWith("DONE:")
            || upper.StartsWith("CONCLUÍD") || upper.StartsWith("CONVERSÃO CONCLUÍDA")
            || upper.StartsWith("CONVERSION COMPLETE") || upper.StartsWith("LOTE ") && upper.Contains("100")
            || upper.StartsWith("BATCH ") && upper.Contains("100"))
            return LogSeverity.Success;
        if (upper.StartsWith("ENTRADA ") || upper.StartsWith("INPUT ") || upper.StartsWith("BATCH ")
            || upper.StartsWith("LOTE ") || upper.StartsWith("COMPRIMINDO") || upper.StartsWith("COMPRESSING")
            || upper.StartsWith("ENCODING") || upper.StartsWith("EXTRAINDO") || upper.StartsWith("EXTRACTING")
            || upper.StartsWith("DESCOMPACTANDO") || upper.StartsWith("VERIFICANDO") || upper.StartsWith("VERIFYING")
            || upper.StartsWith("ANALYZING") || upper.StartsWith("ANALISANDO") || upper.StartsWith("TIPO:")
            || upper.StartsWith("TYPE:") || upper.StartsWith("ARCHIVE REMOVED") || upper.StartsWith("ARQUIVO REMOVIDO")
            || upper.StartsWith("TOOL STDOUT:") || upper.StartsWith("PROFILE:") || upper.StartsWith("PERFIL:")
            || upper.StartsWith("ENCODER:") || upper.StartsWith("CODIFICADOR:"))
            return LogSeverity.Step;
        return LogSeverity.Info;
    }

    public static bool MatchesFilter(LogSeverity severity, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter.Equals("All", StringComparison.OrdinalIgnoreCase))
            return true;
        if (filter.Equals("Errors", StringComparison.OrdinalIgnoreCase))
            return severity == LogSeverity.Error;
        if (filter.Equals("Warnings", StringComparison.OrdinalIgnoreCase))
            return severity is LogSeverity.Warning or LogSeverity.Error;
        if (filter.Equals("Steps", StringComparison.OrdinalIgnoreCase))
            return severity is LogSeverity.Step or LogSeverity.Success or LogSeverity.Warning or LogSeverity.Error;
        return true;
    }

    public List<ActivityEntry> Snapshot(string filter, int max = VisibleCapacity)
    {
        lock (gate)
        {
            var matching = ring.Where(e => MatchesFilter(e.Severity, filter)).ToList();
            if (matching.Count > max) matching = matching.GetRange(matching.Count - max, max);
            return matching;
        }
    }

    public List<ActivityEntry> Since(long afterSequence, string filter, int max = VisibleCapacity)
    {
        lock (gate)
        {
            return ring.Where(e => e.Sequence > afterSequence && MatchesFilter(e.Severity, filter))
                .TakeLast(max).ToList();
        }
    }

    public string ExportText(string filter = "All")
    {
        Flush(1500);
        string path;
        lock (gate) path = filePath;
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var lines = new List<string>();
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    LogSeverity severity = ParseTag(line);
                    if (MatchesFilter(severity, filter)) lines.Add(line);
                }
                return string.Join(Environment.NewLine, lines) + (lines.Count > 0 ? Environment.NewLine : "");
            }
            catch (Exception) { }
        }
        List<ActivityEntry> snapshot;
        lock (gate) snapshot = ring.Where(e => MatchesFilter(e.Severity, filter)).ToList();
        return string.Join(Environment.NewLine, snapshot.Select(FormatLine)) + Environment.NewLine;
    }

    public bool ExportTo(string path, string filter = "All")
    {
        try
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, ExportText(filter), new UTF8Encoding(false));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static LogSeverity ParseTag(string line)
    {
        if (line.Contains("[ERROR]", StringComparison.Ordinal)) return LogSeverity.Error;
        if (line.Contains("[WARN]", StringComparison.Ordinal)) return LogSeverity.Warning;
        if (line.Contains("[OK]", StringComparison.Ordinal)) return LogSeverity.Success;
        if (line.Contains("[STEP]", StringComparison.Ordinal)) return LogSeverity.Step;
        return LogSeverity.Info;
    }

    public static string FormatLine(ActivityEntry entry)
    {
        string prefix = entry.Time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
            + " [" + Tag(entry.Severity) + "]"
            + (entry.Stage.Length > 0 ? " [" + StageTag(entry.Stage) + "]" : "")
            + (entry.Context.Length > 0 ? " [" + entry.Context + "]" : "");
        return prefix + " " + entry.Text;
    }

    public void Close()
    {
        lock (gate)
        {
            if (closedWriter) return;
            closedWriter = true;
        }
        stopping = true;
        try { signal.Set(); } catch (Exception) { }
        if (writerThread != null && writerThread.IsAlive)
            writerThread.Join(3000);
        if (writerThread == null || !writerThread.IsAlive)
        {
            try { signal.Dispose(); } catch (Exception) { }
        }
    }

    public void Dispose() => Close();
}
