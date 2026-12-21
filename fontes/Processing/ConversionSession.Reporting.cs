
sealed partial class ConversionSession
{
    void Say(string text)
    {
        lock (_logLock)
        {
            _report(text);
            if (!text.StartsWith("GUI_") && !text.StartsWith("Etapa:"))
            {
                try
                {
                    if (sessionLog == null)
                    {
                        string path = Path.Combine(_temporaryDirectory, "log.txt");
                        Directory.CreateDirectory(_temporaryDirectory);
                        sessionLog = new StreamWriter(new FileStream(path, FileMode.Append,
                            FileAccess.Write, FileShare.ReadWrite, 4096, FileOptions.SequentialScan),
                            new UTF8Encoding(false), 4096)
                        {
                            AutoFlush = true
                        };
                    }
                    sessionLog.WriteLine(text);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                CrashReporter.Write(text);
            }
        }
    }

    void CloseSessionLog()
    {
        lock (_logLock)
        {
            try { sessionLog?.Dispose(); } catch (Exception) { }
            sessionLog = null;
        }
    }

    void Show(GameInfo game)
    {
        Say("GUI_GAME:" + System.Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonData.Write(game))));
    }

    int progressIndex = -1;
    int progressTotal;
    string activeToolStage = "";
    Func<double, double> activeToolTransform;

    void SetToolStage(string stage, Func<double, double> transform = null)
    {
        activeToolStage = stage ?? "";
        activeToolTransform = transform;
    }

    void ClearToolStage()
    {
        activeToolStage = "";
        activeToolTransform = null;
    }

    void SendProgressEvent(ProgressEvent progress)
    {
        try
        {
            Say("GUI_PROGRESS:" + System.Convert.ToBase64String(
                Encoding.UTF8.GetBytes(JsonData.Write(progress))));
        }
        catch (Exception) { }
    }

    void ProgressStartEntry(int index, int total, bool extraction, string file)
    {
        progressIndex = index;
        progressTotal = total;
        SendProgressEvent(new ProgressEvent
        {
            Event = "start", Index = index, Total = total, Extraction = extraction, File = file ?? ""
        });
        ProgressStage(ProgressTracker.Preparing, null, true);
    }

    void ProgressStage(string stage, double? fraction = null, bool indeterminate = false)
    {
        if (progressIndex < 0) return;
        SendProgressEvent(new ProgressEvent
        {
            Event = "stage", Index = progressIndex, Total = progressTotal, Stage = stage,
            HasFraction = fraction.HasValue && !indeterminate,
            Fraction = fraction.HasValue ? Math.Clamp(fraction.Value, 0, 1) : 0,
            Indeterminate = indeterminate || !fraction.HasValue
        });
    }

    void ProgressEndEntry(string outcome)
    {
        if (progressIndex < 0) return;
        var progress = new ProgressEvent
        {
            Event = "entry-end", Index = progressIndex, Total = progressTotal, Outcome = outcome,
            Success = _successfulEntries, Existing = _existingEntries, Failed = _failedEntries
        };
        progressIndex = -1;
        SendProgressEvent(progress);
    }

    void ReportToolProgress(double fraction)
    {
        if (activeToolStage.Length == 0) return;
        double mapped = activeToolTransform != null
            ? activeToolTransform(Math.Clamp(fraction, 0, 1))
            : Math.Clamp(fraction, 0, 1);
        ProgressStage(activeToolStage, mapped, false);
    }
}
