/// <summary>User-created conversion profile persisted in existing preferences.
/// Contains only compression parameters; never owns original deletion, threads,
/// verification or online/tool settings.</summary>
sealed class CustomConversionProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "PS2";
    public string Media { get; set; } = "Auto";
    public string Version { get; set; } = "v5";
    public string CdCodecs { get; set; } = "cdzs";
    public string DvdCodecs { get; set; } = "zstd";
    public int CdHunk { get; set; } = 19584;
    public int DvdHunk { get; set; } = 4096;

    public CustomConversionProfile Copy() => new()
    {
        Id = Id, Name = Name, Platform = Platform, Media = Media, Version = Version,
        CdCodecs = CdCodecs, DvdCodecs = DvdCodecs, CdHunk = CdHunk, DvdHunk = DvdHunk
    };
}
