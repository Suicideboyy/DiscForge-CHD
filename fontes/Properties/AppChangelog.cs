
static class AppChangelog
{
    // User-visible history lives with localized data, independently of UI code.
    static readonly Dictionary<string, string[]> Entries =
        JsonData.ReadResource<Dictionary<string, string[]>>("changelog.json");

    static string ApplyStage(string text)
    {
        if (Stage.Length == 0) return text;
        return text.Replace("DiscForge CHD " + Version + " —", DisplayName + " —");
    }

    static string Stage => AppInfo.Stage;
    static string Version => AppInfo.Version;
    static string DisplayName => AppInfo.DisplayName;

    public static readonly string Text = ApplyStage(String.Join("\r\n", Entries["en"]));
    public static readonly string PortugueseText = ApplyStage(String.Join("\r\n", Entries["pt-BR"]));
}