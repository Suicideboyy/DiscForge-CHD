
// Native telemetry snapshot: C# owns values, history and native XAML chart rendering.
sealed class TelemetrySnapshot
{
    public string Type => "sample";
    public DateTime Timestamp { get; set; }
    public double? CpuPercent { get; set; }
    public double? ReadMiBps { get; set; }
    public double? WriteMiBps { get; set; }
    public double? SpeedMiBps { get; set; }
    public double? RemainingSeconds { get; set; }
    public double StagePercent { get; set; }
    public double BatchPercent { get; set; }
    public bool Running { get; set; }

    public static TelemetrySnapshot From(PerformanceSample sample, double stage, double batch,
        double? speedMiBps = null, double? remainingSeconds = null, bool running = false)
    {
        const double Mebibyte = 1048576.0;
        return new TelemetrySnapshot
        {
            Timestamp = DateTime.UtcNow,
            CpuPercent = sample.CpuPercent,
            ReadMiBps = sample.ReadBytesPerSecond / Mebibyte,
            WriteMiBps = sample.WriteBytesPerSecond / Mebibyte,
            SpeedMiBps = speedMiBps,
            RemainingSeconds = remainingSeconds,
            StagePercent = stage,
            BatchPercent = batch,
            Running = running
        };
    }
}

sealed class TelemetryHistoryPoint
{
    public string Timestamp = "";
    public double? CpuPercent;
    public double? ReadMiBps;
    public double? WriteMiBps;
    public double? SpeedMiBps;
    public double? RemainingSeconds;
    public double StagePercent;
    public double BatchPercent;
    public bool Running;
}
