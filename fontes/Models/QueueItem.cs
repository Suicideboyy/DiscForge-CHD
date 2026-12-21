sealed class QueueItem
{
    public string Path = "";
    public string Root = "";
    public string Name = "";
    public string Kind = "Disc"; // Disc, Archive
    public string Format = "";
    public long Size;
    public string System = "";
    public string Media = ""; // CD, DVD or empty
    public string Serial = "";
    public string OriginalSerial = "";
    public string VolumeLabel = "";
    public string Region = "";
    public string TitleHint = "";
    public string Detection = "";
    public bool Probed;
    public bool Valid = true;
    public bool MediaAmbiguous;
    public string DetailKey = "Ready";
    public long ChdSize;
    public string ChdFormat = "";

    public override string ToString() => Name;
}
