enum LogSeverity
{
    Info,
    Step,
    Success,
    Warning,
    Error
}

sealed class ActivityEntry
{
    public long Sequence;
    public DateTimeOffset Time;
    public LogSeverity Severity;
    public string Text = "";
    public string Context = "";
    public string Raw = "";
    public string Stage = "";
}
