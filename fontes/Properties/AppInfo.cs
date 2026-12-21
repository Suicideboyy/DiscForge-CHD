static class AppInfo
{
    public const string Name = "DiscForge CHD";
#if DISCFORGE_STAGE_DEV
    public const string Stage = "DEV";
#else
    public const string Stage = "";
#endif
    public const string BugEmail = "andrethiesen@live.com";
    public static readonly string Version = ResolveVersion();
    public static readonly string DisplayVersion = Stage.Length > 0 ? Version + " " + Stage : Version;
    public static readonly string DisplayName = Name + " " + DisplayVersion;
    public static readonly string UserAgent = "DiscForge-CHD/" + Version;

    static string ResolveVersion()
    {
        var assemblyVersion = typeof(AppInfo).Assembly.GetName().Version;
        if (assemblyVersion != null)
            return assemblyVersion.Major + "." + assemblyVersion.Minor + "." + assemblyVersion.Build;
        return "0.0.0";
    }
}
