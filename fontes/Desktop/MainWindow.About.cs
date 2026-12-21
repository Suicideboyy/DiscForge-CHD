
sealed partial class MainWindow
{
    static UIElement PageHeading(string title, string subtitle)
    {
        var body = new StackPanel { Spacing = 2 };
        body.Children.Add(VisualTheme.PageTitle(Localization.T(title)));
        body.Children.Add(VisualTheme.Meta(Localization.T(subtitle)));
        return body;
    }

    void UpdateAboutChdman()
    {
        var selection = BundledTools.Selection;
        string variant = selection == null
            ? Localization.T("Unavailable")
            : selection.Variant == ChdmanVariant.Custom
                ? Localization.T("Custom override") : selection.DisplayName;
        string reason = selection?.Reason ?? BundledTools.PreparationError ?? "";
        var v4 = ChdmanSelector.EvaluateChdV4(BundledTools.Cpu);
        string wrapper = v4.Compatible
            ? Localization.T("Generic x64 (compatible with this CPU)")
            : Localization.T("Generic x64 (requires Windows x64)");
        aboutChdman.Text = "CHDman: MAME " + ChdmanSelector.MameVersion
            + " • commit " + ChdmanSelector.MameCommit
            + "\n" + Localization.T("Active variant") + ": " + variant
            + "\n" + Localization.T("Selection reason") + ": " + reason
            + "\n" + Localization.T("CHD v4 wrapper") + ": " + wrapper;
    }

    UIElement BuildAbout()
    {
        var page = new StackPanel { Padding = new Thickness(16, 14, 16, 16), Spacing = 14 };
        page.Children.Add(PageHeading("About", "Convert PS1 and PS2 disc images to verified CHDs."));
        var info = VisualTheme.Section("", "About DiscForge CHD");
        var release = VisualTheme.Text(
            Localization.T("VERSION ") + AppInfo.DisplayVersion + " · " + Localization.T("Built on ")
            + BuildInfo.Date, 12, true);
        info.Children.Add(release);
        var technologies = "C# 14 • .NET 10 • Windows x64"
            + "\nWinUI 3 / Windows App SDK 2.7.2 (native controls)"
            + "\nSharpCompress 0.50.12"
            + "\nC++20 / GCC 16.2 / LTO"
            + "\n" + (Localization.IsPortuguese ? "Metadados" : "Metadata")
            + ": PSX Data Center. "
            + (Localization.IsPortuguese ? "Capas" : "Covers")
            + ": xlenore/ps2-covers, xlenore/psx-covers. "
            + (Localization.IsPortuguese ? "Os componentes de terceiros pertencem aos seus autores."
                : "Third-party components remain with their authors.");
        aboutChdman.FontSize = 12;
        aboutChdman.TextWrapping = TextWrapping.Wrap;
        UpdateAboutChdman();
        info.Children.Add(aboutChdman);
        var techBlock = VisualTheme.Meta(technologies);
        techBlock.TextWrapping = TextWrapping.Wrap;
        info.Children.Add(techBlock);
        page.Children.Add(VisualTheme.Card(info, 16));
        var report = new Button();
        VisualTheme.Secondary(report);
        AppIcons.SetButton(report, AppGlyph.Warning, Localization.T("Report issue"));
        report.HorizontalAlignment = HorizontalAlignment.Left;
        report.Click += async (_, _) => await ReportIssueAsync();
        page.Children.Add(report);
        aboutChanges.HorizontalAlignment = HorizontalAlignment.Stretch;
        aboutChanges.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        aboutChanges.Content = VisualTheme.Text(Localization.IsPortuguese
            ? AppChangelog.PortugueseText : AppChangelog.Text);
        page.Children.Add(aboutChanges);
        return new ScrollViewer
        {
            Content = page, Background = null,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }
}
