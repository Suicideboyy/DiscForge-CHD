/// <summary>Machine-readable progress event streamed by the conversion engine as
/// GUI_PROGRESS (base64 JSON) so bars, status, log and telemetry share one source.</summary>
sealed class ProgressEvent
{
    public string Event = ""; // start | stage | entry-end
    public int Index;
    public int Total;
    public string Stage = "";
    public bool Indeterminate;
    public bool HasFraction;
    public double Fraction;
    public bool Extraction;
    public string Outcome = ""; // success | existing | failed | cancelled
    public int Success;
    public int Existing;
    public int Failed;
    public string File = "";
}

/// <summary>Pure current-file and total-queue progress model. The current-file
/// bar represents the complete entry cycle (preparation, extraction, conversion,
/// verification, promotion and cleanup) with weighted stages and never resets
/// between stage transitions. Unmeasurable stages are indeterminate.</summary>
sealed class ProgressTracker
{
    public const string Preparing = "preparing";
    public const string Extracting = "extracting";
    public const string Converting = "converting";
    public const string Verifying = "verifying";
    public const string Promoting = "promoting";
    public const string Cleanup = "cleanup";
    public static readonly string[] StageOrder =
        { Preparing, Extracting, Converting, Verifying, Promoting, Cleanup };
    static readonly double[] WithExtraction = { 0.04, 0.22, 0.56, 0.14, 0.03, 0.01 };
    static readonly double[] WithoutExtraction = { 0.04, 0.0, 0.78, 0.14, 0.03, 0.01 };

    double stageBase;
    double floorFraction;
    double lastEntryFraction;
    double cancelledFraction;

    public int TotalEntries { get; private set; }
    public int CurrentIndex { get; private set; } = -1;
    public bool EntryActive { get; private set; }
    public bool HasExtraction { get; private set; } = true;
    public string Stage { get; private set; } = "";
    public bool StageIndeterminate { get; private set; }
    public double StageFraction { get; private set; }
    public int Success { get; private set; }
    public int Existing { get; private set; }
    public int Failed { get; private set; }
    public int Cancelled { get; private set; }
    public bool PauseRequested { get; private set; }
    public bool CancelRequested { get; private set; }
    public string CurrentOutcome { get; private set; } = "";
    public string CurrentFile { get; private set; } = "";

    public int Finished => Success + Existing + Failed;
    public int Remaining => Math.Max(0, TotalEntries - Finished);
    public bool Completed => EntryActive == false && TotalEntries > 0 && Finished >= TotalEntries;

    double WeightOf(string stage)
    {
        double[] weights = HasExtraction ? WithExtraction : WithoutExtraction;
        int index = Array.IndexOf(StageOrder, stage);
        return index < 0 ? 0 : weights[index];
    }

    double ComputeFraction()
    {
        if (Stage.Length == 0) return stageBase;
        double weight = WeightOf(Stage);
        if (StageIndeterminate) return stageBase;
        return Math.Clamp(stageBase + weight * Math.Clamp(StageFraction, 0, 1), 0, 1);
    }

    double UpdateFloor()
    {
        floorFraction = Math.Max(floorFraction, ComputeFraction());
        return Math.Max(floorFraction, ComputeFraction());
    }

    public double EntryFraction
    {
        get
        {
            if (!EntryActive) return lastEntryFraction;
            UpdateFloor();
            return floorFraction;
        }
    }

    public bool EntryIndeterminate => EntryActive && StageIndeterminate;
    public double EntryPercent => EntryFraction * 100.0;

    public double QueueFraction
    {
        get
        {
            if (TotalEntries <= 0) return 0;
            double processed = Finished + cancelledFraction + (EntryActive ? EntryFraction : 0);
            return Math.Clamp(processed / TotalEntries, 0, 1);
        }
    }

    public bool QueueIndeterminate => EntryActive && StageIndeterminate;
    public double QueuePercent => QueueFraction * 100.0;

    public bool CanEstimate =>
        EntryActive && !StageIndeterminate && !PauseRequested && !CancelRequested
        && Stage is not ("" or Preparing or Cleanup);

    public void Reset()
    {
        TotalEntries = 0;
        CurrentIndex = -1;
        EntryActive = false;
        HasExtraction = true;
        Stage = "";
        StageIndeterminate = false;
        StageFraction = 0;
        Success = Existing = Failed = Cancelled = 0;
        PauseRequested = CancelRequested = false;
        CurrentOutcome = "";
        CurrentFile = "";
        stageBase = floorFraction = lastEntryFraction = cancelledFraction = 0;
    }

    public void BeginRun(int total)
    {
        Reset();
        TotalEntries = Math.Max(0, total);
    }

    public void StartEntry(int index, int total, bool extraction, string file = "")
    {
        if (index == 0)
        {
            int keepTotal = total;
            Reset();
            TotalEntries = Math.Max(0, keepTotal);
        }
        TotalEntries = Math.Max(TotalEntries, Math.Max(0, total));
        CurrentIndex = index;
        EntryActive = true;
        HasExtraction = extraction;
        Stage = Preparing;
        StageIndeterminate = true;
        StageFraction = 0;
        CurrentOutcome = "";
        CurrentFile = file ?? "";
        stageBase = floorFraction = 0;
        lastEntryFraction = 0;
    }

    public void BeginStage(string stage, bool indeterminate, double fraction = 0)
    {
        if (!EntryActive || string.IsNullOrEmpty(stage)) return;
        if (Stage == stage && !indeterminate)
        {
            if (!StageIndeterminate)
            {
                StageFraction = Math.Max(StageFraction, Math.Clamp(fraction, 0, 1));
                UpdateFloor();
            }
            return;
        }
        string previous = Stage;
        if (previous.Length > 0 && previous != stage && stage != Cleanup)
        {
            int previousIndex = Array.IndexOf(StageOrder, previous);
            int nextIndex = Array.IndexOf(StageOrder, stage);
            if (previousIndex >= 0 && nextIndex > previousIndex)
                stageBase = Math.Min(1.0, stageBase + WeightOf(previous));
        }
        Stage = stage;
        StageIndeterminate = indeterminate;
        StageFraction = Math.Clamp(fraction, 0, 1);
        if (!indeterminate) StageFraction = Math.Max(0, StageFraction);
        if (EntryActive) UpdateFloor();
    }

    public void SetStageFraction(double fraction)
    {
        if (!EntryActive) return;
        StageIndeterminate = false;
        StageFraction = Math.Clamp(fraction, 0, 1);
        UpdateFloor();
    }

    public void MarkPauseRequested() => PauseRequested = true;
    public void MarkCancelRequested() => CancelRequested = true;

    public void CompleteEntry(string outcome, int success, int existing, int failed)
    {
        outcome = outcome ?? "";
        Success = Math.Max(0, success);
        Existing = Math.Max(0, existing);
        Failed = Math.Max(0, failed);
        CurrentOutcome = outcome;
        if (outcome.Equals("cancelled", StringComparison.OrdinalIgnoreCase))
        {
            Cancelled++;
            cancelledFraction = floorFraction;
            EntryActive = false;
            lastEntryFraction = floorFraction;
            StageIndeterminate = false;
            return;
        }
        EntryActive = false;
        stageBase = floorFraction = 1.0;
        lastEntryFraction = 1.0;
        Stage = Cleanup;
        StageIndeterminate = false;
        StageFraction = 1.0;
    }

    public void Apply(ProgressEvent progress)
    {
        if (progress == null) return;
        switch ((progress.Event ?? "").ToLowerInvariant())
        {
            case "start":
                StartEntry(progress.Index, progress.Total, progress.Extraction, progress.File);
                break;
            case "stage":
                BeginStage(progress.Stage,
                    progress.Indeterminate || !progress.HasFraction,
                    progress.HasFraction ? progress.Fraction : 0);
                break;
            case "entry-end":
                CompleteEntry(progress.Outcome, progress.Success, progress.Existing, progress.Failed);
                break;
        }
    }

    public void LegacyBatch(int done, int total, int success = -1, int existing = -1, int failed = -1)
    {
        if (total > 0) TotalEntries = total;
        if (success >= 0) Success = success;
        if (existing >= 0) Existing = existing;
        if (failed >= 0) Failed = failed;
        if (total > 0 && done >= total && success < 0 && existing < 0 && failed < 0)
        {
            // Legacy batch-only line has no breakdown; mark processed entries complete.
            if (EntryActive) CompleteEntry("success", Math.Max(1, total), 0, 0);
            else if (Finished < total) Success = total;
        }
    }

    public static string StageDisplayKey(string stage) => stage switch
    {
        Preparing => "Preparing",
        Extracting => "Extracting",
        Converting => "Converting",
        Verifying => "Verifying",
        Promoting => "Promoting",
        Cleanup => "Cleaning up",
        _ => "Processing"
    };

    public static double? EffectiveSpeedMiBps(long processedBytes, TimeSpan elapsed,
        ProgressTracker tracker)
    {
        if (tracker == null || !tracker.CanEstimate) return null;
        if (processedBytes <= 0 || elapsed.TotalSeconds <= 0.3) return null;
        double value = processedBytes / 1048576.0 / elapsed.TotalSeconds;
        return value > 0 && double.IsFinite(value) ? value : null;
    }

    public static double? RemainingSeconds(long processedBytes, long totalBytes,
        double? speedMiBps, ProgressTracker tracker)
    {
        if (tracker == null || !tracker.CanEstimate) return null;
        if (!speedMiBps.HasValue || speedMiBps.Value <= 0 || totalBytes <= 0) return null;
        long remaining = Math.Max(0, totalBytes - processedBytes);
        if (remaining <= 0) return null;
        double seconds = remaining / 1048576.0 / speedMiBps.Value;
        return double.IsFinite(seconds) && seconds >= 0 ? seconds : null;
    }
}
