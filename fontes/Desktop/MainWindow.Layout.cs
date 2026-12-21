using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;

sealed partial class MainWindow : Window
{
    const double TitleBarHeight = 30;
    const double MediumWidth = 760;
    const double WideWidth = 1120;
    const double UltraWidth = 1760;
    const double Hysteresis = 24;

    public MainWindow(string[] args)
    {
        Title = AppInfo.DisplayName;
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "discforge.ico");
        if (File.Exists(icon)) AppWindow.SetIcon(icon);
        activityLog = new ActivityLog();
        game = new GamePanel(coverStore);
        game.CoverActivated += OpenCoverViewer;
        game.ActivityReported += (text, severity) => AddActivity(text, severity);
        game.WorkStateChanged += OnGameWorkStateChanged;
        LoadPreferences();
        stagedChdmanPath = (preferences.ChdmanPath ?? "").Trim();
        stagedChdmanPreference = ChdmanSelector.NormalizePreference(preferences.ChdmanPreference);
        BuildShell();
        ConnectEvents();
        ApplyLoadedPreferences();
        MaximizeWindow();
        // Index loading and tool hashing/probing run off the UI thread so the
        // window becomes responsive immediately and close can be processed.
        runtimePreparationTask = PrepareRuntimeAsync();
        startupQueueTask = runtimePreparationTask;
        StartStartupQueueRestore();
        if (args.Length == 2 && args[0] == "--ui-smoke") { _ = RunSmokeAsync(args[1]); }
        else if (args.Length >= 2 && args[0] == "--p13-startup-test")
        {
            _ = RunStartupQueueTestAsync(args[1], args.Length >= 3 ? args[2] : "");
        }
        else if (args.Length >= 6 && args[0] == "--p13-ui-cancel-test")
        {
            _ = RunUiCancelTestAsync(args[1], args[2], args[3], args[4], args[5]);
        }
        else if (args.Length == 2 && args[0] == "--startup-check") { _ = RunStartupCheckAsync(args[1]); }
        else if (args.Length >= 6 && args[0] == "--conversion-ui-test")
        {
            _ = RunConversionUiTestAsync(args[1], args[2], args[3], args[4], args[5]);
        }
        else if (args.Length >= 3 && args[0] == "--p15-ui-test")
        {
            _ = RunP15UiTestAsync(args[1], args[2]);
        }
        else if (args.Length >= 3 && args[0] == "--p161-ui-test")
        {
            _ = RunP161UiTestAsync(args[1], args[2], args.Length >= 4 ? args[3] : "");
        }
        else if (args.Length >= 3 && args[0] == "--p162-ui-test")
        {
            _ = RunP162UiTestAsync(args[1], args[2], args.Length >= 4 ? args[3] : "");
        }
        else if (args.Length >= 3 && args[0] == "--p18-ui-test")
        {
            _ = RunP18UiTestAsync(args[1], args[2]);
        }
        else if (args.Length >= 3 && args[0] == "--p20-ui-capture")
        {
            _ = RunP20UiCaptureAsync(args[1], args[2]);
        }
        else if (args.Length >= 2 && args[0] == "--p162-startup-test")
        {
            _ = RunP162StartupTestAsync(args[1]);
        }
        else if (args.Length >= 2 && args[0] == "--p162-close-analysis-test")
        {
            _ = RunP162CloseAnalysisTestAsync(args[1]);
        }
        else if (args.Length >= 3 && args[0] == "--p162-real-test")
        {
            _ = RunP162RealTestAsync(args[1], args[2], args.Length >= 4 ? args[3] : "");
        }
    }

    async Task PrepareRuntimeAsync()
    {
        string chdmanPath = stagedChdmanPath ?? "";
        string preference = stagedChdmanPreference ?? ChdmanSelector.PreferenceAuto;
        try
        {
            var prep = await Task.Run(() =>
            {
                var index = AnalysisIndex.Load(Path.Combine(AppPaths.UserData, "analysis-index.json"));
                Exception stageError = null;
                try
                {
                    BundledTools.Stage(new EncoderSettings
                    {
                        ChdmanPath = chdmanPath,
                        ChdmanPreference = preference
                    });
                }
                catch (Exception ex) { stageError = ex; }
                return (index, stageError);
            });
            analysisIndex = prep.index;
            if (prep.stageError != null)
            {
                CrashReporter.Write("Tool preparation failed: " + prep.stageError.Message);
                if (!closed)
                {
                    activityLog.Add("Warning: tool preparation failed: " + prep.stageError.Message,
                        LogSeverity.Warning);
                }
            }
            if (analysisIndex.WasRecovered)
                activityLog.Add(Localization.T("Analysis index corrupted or unreadable; rebuilt."),
                    LogSeverity.Warning);
            else if (analysisIndex.WasResetForVersion)
                activityLog.Add(Localization.T("Analysis index version changed; rebuilding."),
                    LogSeverity.Info);
        }
        catch (Exception ex)
        {
            analysisIndex = AnalysisIndex.Load(Path.Combine(AppPaths.UserData, "analysis-index.json"));
            CrashReporter.Write("Runtime preparation failed: " + ex.Message);
            if (!closed)
                activityLog.Add("Warning: runtime preparation failed: " + ex.Message,
                    LogSeverity.Warning);
        }
        finally
        {
            runtimePrepared = true;
        }
        if (closed) return;
        UpdateChdmanStatusText();
        UpdateAboutChdman();
        logPanel?.Invalidate();
        UpdateStartEnabled();
    }

    void MaximizeWindow()
    {
        try
        {
            if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                presenter.Maximize();
        }
        catch (Exception ex) { CrashReporter.Write("Maximize failed: " + ex.Message); }
    }

    void BuildShell()
    {
        micaActive = TryEnableMica();
        workspace = new Grid
        {
            Background = micaActive ? null : VisualTheme.Canvas,
            RequestedTheme = ElementTheme.Dark
        };
        workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        titleBar = BuildTitleBar();
        workspace.Children.Add(titleBar);
        var header = BuildHeader();
        Grid.SetRow(header, 1);
        workspace.Children.Add(header);
        pageHost = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        Grid.SetRow(pageHost, 2);
        workspace.Children.Add(pageHost);
        BuildPages();
        Content = workspace;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(titleBar);
        workspace.SizeChanged += (_, _) =>
        {
            UpdateAdaptiveLogHeight();
            UpdateCompressionVisibility();
        };
    }

    void BuildPages()
    {
        int selected = Math.Clamp(currentPage, 0, 2);
        pages = new UIElement[] { BuildConversionPage(), BuildToolSettings(), BuildAbout() };
        ShowPage(selected);
    }

    bool TryEnableMica()
    {
        try
        {
            if (VisualTheme.HighContrast) return false;
            if (!MicaController.IsSupported()) return false;
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
            return true;
        }
        catch (Exception) { return false; }
    }

    Grid BuildTitleBar()
    {
        var bar = new Grid { MinHeight = TitleBarHeight };
        var name = VisualTheme.Text(AppInfo.Name, 11.5, true);
        name.Foreground = VisualTheme.Muted;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(14, 0, 200, 0);
        bar.Children.Add(name);
        return bar;
    }

    Border BuildHeader()
    {
        headerGrid = new Grid { ColumnSpacing = 14, RowSpacing = 2 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        headerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });

        headerIdentity = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        try
        {
            string png = Path.Combine(AppContext.BaseDirectory, "Assets", "discforge.png");
            if (File.Exists(png))
                headerIdentity.Children.Add(new Image
                {
                    Source = new BitmapImage(new Uri(png)), Width = 22, Height = 22,
                    VerticalAlignment = VerticalAlignment.Center
                });
        }
        catch (Exception) { }
        brandName = VisualTheme.Text("DiscForge CHD", 15.5, true);
        brandName.VerticalAlignment = VerticalAlignment.Center;
        headerIdentity.Children.Add(brandName);
        headerGrid.Children.Add(headerIdentity);

        headerNav = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left
        };
        navConversion = CreateNavButton("Conversion", 0);
        navSettings = CreateNavButton("Settings", 1);
        navAbout = CreateNavButton("About", 2);
        headerNav.Children.Add(navConversion);
        headerNav.Children.Add(navSettings);
        headerNav.Children.Add(navAbout);
        Grid.SetColumn(headerNav, 1);
        headerNav.Margin = new Thickness(10, 0, 0, 0);
        headerGrid.Children.Add(headerNav);

        headerStatus = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right
        };
        statusHeader = VisualTheme.Meta("");
        queueHeader = VisualTheme.Meta("");
        headerElapsed = VisualTheme.Meta("");
        headerStatus.Children.Add(statusHeader);
        headerStatus.Children.Add(VisualTheme.Meta("•"));
        headerStatus.Children.Add(queueHeader);
        headerStatus.Children.Add(VisualTheme.Meta("•"));
        headerStatus.Children.Add(headerElapsed);
        Grid.SetColumn(headerStatus, 2);
        headerGrid.Children.Add(headerStatus);

        headerGrid.SizeChanged += (_, _) => ApplyHeaderReflow(headerGrid.ActualWidth);
        return new Border
        {
            Background = VisualTheme.Surface,
            BorderBrush = VisualTheme.Outline,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 7, 16, 7),
            Child = headerGrid
        };
    }

    Button CreateNavButton(string key, int page)
    {
        var button = new Button { MinHeight = 32, Padding = new Thickness(11, 4, 11, 4) };
        AppGlyph glyph = page == 0 ? AppGlyph.Conversion : page == 1 ? AppGlyph.Settings : AppGlyph.About;
        AppIcons.SetButton(button, glyph, Localization.T(key), null, AppIcons.SizeNav);
        VisualTheme.Nav(button, page == currentPage);
        AutomationProperties.SetName(button, Localization.T(key));
        button.Click += (_, _) => ShowPage(page);
        return button;
    }

    internal static bool ComputeHeaderCompact(bool? previous, double width)
    {
        const double threshold = 860;
        if (previous == true) return width < threshold + Hysteresis;
        if (previous == false) return width < threshold - Hysteresis;
        return width < threshold;
    }

    void ApplyHeaderReflow(double width)
    {
        bool compact = ComputeHeaderCompact(lastHeaderCompact, width);
        if (lastHeaderCompact == compact) return;
        lastHeaderCompact = compact;
        headerGrid.RowDefinitions[1].Height = compact ? GridLength.Auto : new GridLength(0);
        Grid.SetRow(headerStatus, compact ? 1 : 0);
        Grid.SetColumn(headerStatus, compact ? 0 : 2);
        Grid.SetColumnSpan(headerStatus, compact ? 2 : 1);
        headerStatus.Margin = compact ? new Thickness(14, 0, 0, 0) : new Thickness(0);
        headerStatus.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    void ShowPage(int index)
    {
        if (index < 0 || index >= pages.Length || pageHost == null) return;
        currentPage = index;
        pageHost.Content = pages[index];
        UpdateNavStyles();
    }

    void UpdateNavStyles()
    {
        VisualTheme.Nav(navConversion, currentPage == 0);
        VisualTheme.Nav(navSettings, currentPage == 1);
        VisualTheme.Nav(navAbout, currentPage == 2);
    }

    void RebuildNavigation(int selected = 0)
    {
        bool noticeOpen = pathNotice.IsOpen;
        string noticeTitle = pathNotice.Title;
        string noticeMessage = pathNotice.Message;
        if (cdCodecChoices.Count > 0) preservedCdCodecs = SelectedCodecs(cdCodecChoices);
        if (dvdCodecChoices.Count > 0) preservedDvdCodecs = SelectedCodecs(dvdCodecChoices);
        pageHost.Content = null;
        foreach (var page in pages) DetachTree(page);
        pages = Array.Empty<UIElement>();
        profileOptions.Clear();
        cdCodecs.Children.Clear();
        dvdCodecs.Children.Clear();
        cdCodecChoices.Clear();
        dvdCodecChoices.Clear();
        helpButtons.Clear();
        layoutMode = -1;
        lastHeaderCompact = null;
        currentPage = selected;
        BuildPages();
        ApplyControlLabels();
        if (noticeOpen)
        {
            pathNotice.Title = noticeTitle;
            pathNotice.Message = noticeMessage;
            pathNotice.IsOpen = true;
            AutomationProperties.SetName(pathNotice, noticeTitle + " — " + noticeMessage);
        }
        ApplyLogLayoutState();
        logPanel?.RefreshLanguage();
        logPanel?.Refresh(true);
        game.RefreshLanguage();
        telemetry.RefreshLanguage();
        UpdateSpace();
        UpdateQueueUi();
        UpdateSelectedGame();
        UpdateProfileUi();
        UpdateCompatibility();
        UpdateStartEnabled();
        UpdateRetryButton();
        UpdateSelectedProgressState();
    }

    void DetachTree(UIElement element)
    {
        if (element == null || ReferenceEquals(element, game) || ReferenceEquals(element, telemetry)
            || ReferenceEquals(element, logPanel)) return;
        if (element is Panel panel)
        {
            foreach (var child in panel.Children.ToArray()) DetachTree(child);
            panel.Children.Clear();
        }
        else if (element is Border border)
        {
            DetachTree(border.Child);
            border.Child = null;
        }
        else if (element is ScrollViewer scroll)
        {
            DetachTree(scroll.Content as UIElement);
            scroll.Content = null;
        }
        else if (element is ContentControl content)
        {
            DetachTree(content.Content as UIElement);
            content.Content = null;
        }
    }

    UIElement BuildConversionPage()
    {
        pageGrid = new Grid { Margin = new Thickness(16, 12, 16, 14) };
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        pageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        logRowDefinition = new RowDefinition { Height = GridLength.Auto };
        pageGrid.RowDefinitions.Add(logRowDefinition);

        topGrid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        for (int c = 0; c < 4; c++)
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int r = 0; r < 4; r++)
            topGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        filesCard = BuildFilesCard();
        conversionCard = BuildConversionCard();
        gameCard = BuildGameCard();
        telemetryCard = BuildTelemetryCard();
        foreach (var card in new[] { filesCard, conversionCard, gameCard, telemetryCard })
        {
            card.VerticalAlignment = VerticalAlignment.Top;
            card.HorizontalAlignment = HorizontalAlignment.Stretch;
            topGrid.Children.Add(card);
        }
        Grid.SetColumn(conversionCard, 1);
        Grid.SetColumn(gameCard, 2);
        Grid.SetColumn(telemetryCard, 3);
        topGrid.SizeChanged += (_, _) =>
        {
            ApplyTopGridReflow(topGrid.ActualWidth);
            UpdateAdaptiveLogHeight();
        };

        topArea = new ScrollViewer
        {
            Content = topGrid, Background = null,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Auto
        };
        Grid.SetRow(topArea, 0);
        pageGrid.Children.Add(topArea);

        processingCard = BuildProcessingCard();
        processingCard.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(processingCard, 1);
        pageGrid.Children.Add(processingCard);

        logCard = BuildLogCard();
        logCard.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(logCard, 2);
        pageGrid.Children.Add(logCard);
        pageGrid.SizeChanged += (_, _) => UpdateAdaptiveLogHeight();
        ApplyLogLayoutState();
        return pageGrid;
    }

    internal static int ComputeLayoutMode(int? previous, double width)
    {
        if (!previous.HasValue)
            return width >= UltraWidth ? 3 : width >= WideWidth ? 2 : width >= MediumWidth ? 1 : 0;
        int mode = previous.Value;
        if (mode == 0)
        {
            if (width >= MediumWidth + Hysteresis)
                return width >= UltraWidth + Hysteresis ? 3 : width >= WideWidth + Hysteresis ? 2 : 1;
            return 0;
        }
        if (mode == 1)
        {
            if (width < MediumWidth - Hysteresis) return 0;
            if (width >= UltraWidth + Hysteresis) return 3;
            if (width >= WideWidth + Hysteresis) return 2;
            return 1;
        }
        if (mode == 2)
        {
            if (width < MediumWidth - Hysteresis) return 0;
            if (width < WideWidth - Hysteresis) return 1;
            if (width >= UltraWidth + Hysteresis) return 3;
            return 2;
        }
        if (width < WideWidth - Hysteresis)
            return width < MediumWidth ? 0 : 1;
        if (width < UltraWidth - Hysteresis) return 2;
        return 3;
    }

    void ApplyTopGridReflow(double width)
    {
        if (width <= 0) return;
        int mode = ComputeLayoutMode(layoutMode < 0 ? (int?)null : layoutMode, width);
        if (mode == layoutMode) return;
        layoutMode = mode;
        bool medium = mode == 1, wide = mode == 2, ultra = mode == 3;
        topGrid.ColumnDefinitions[0].Width = new GridLength(1.05, GridUnitType.Star);
        topGrid.ColumnDefinitions[1].Width = new GridLength(mode >= 1 ? 1.15 : 0, GridUnitType.Star);
        topGrid.ColumnDefinitions[2].Width = new GridLength(mode >= 2 ? 1.0 : 0, GridUnitType.Star);
        topGrid.ColumnDefinitions[3].Width = ultra ? new GridLength(1.0, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(filesCard, 0);
        Grid.SetColumn(filesCard, 0);
        Grid.SetColumnSpan(filesCard, 1);
        Grid.SetColumnSpan(conversionCard, 1);
        Grid.SetColumnSpan(gameCard, 1);
        Grid.SetColumnSpan(telemetryCard, 1);
        if (mode == 0)
        {
            PlaceCard(conversionCard, 1, 0); PlaceCard(gameCard, 2, 0); PlaceCard(telemetryCard, 3, 0);
        }
        else if (medium)
        {
            PlaceCard(conversionCard, 0, 1); PlaceCard(gameCard, 1, 0); PlaceCard(telemetryCard, 1, 1);
        }
        else if (wide)
        {
            PlaceCard(conversionCard, 0, 1); PlaceCard(gameCard, 0, 2); PlaceCard(telemetryCard, 1, 2);
        }
        else
        {
            PlaceCard(conversionCard, 0, 1); PlaceCard(gameCard, 0, 2); PlaceCard(telemetryCard, 0, 3);
        }
    }

    static void PlaceCard(FrameworkElement card, int row, int column)
    {
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
    }
}
