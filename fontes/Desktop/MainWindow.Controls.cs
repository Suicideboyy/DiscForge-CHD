using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

sealed partial class MainWindow
{
    // Shell and navigation
    Grid workspace;
    Grid titleBar;
    Grid headerGrid;
    StackPanel headerIdentity;
    StackPanel headerNav;
    StackPanel headerStatus;
    Button navConversion, navSettings, navAbout;
    TextBlock brandName, statusHeader, queueHeader, headerElapsed;
    ContentControl pageHost;
    UIElement[] pages = Array.Empty<UIElement>();
    int currentPage;
    bool micaActive;

    // Layout cards
    Grid topGrid;
    Grid pageGrid;
    ScrollViewer topArea;
    RowDefinition logRowDefinition;
    Border filesCard, conversionCard, gameCard, processingCard, logCard, telemetryCard;

    // Files / queue
    readonly TextBox input = new()
    {
        PlaceholderText = "Folder containing your games", MinHeight = VisualTheme.ControlSmall
    };
    readonly TextBox output = new()
    {
        PlaceholderText = "CHD destination", MinHeight = VisualTheme.ControlSmall
    };
    readonly Button browseInput = new() { Content = "Browse…", MinHeight = VisualTheme.ControlSmall };
    readonly Button browseOutput = new() { Content = "Browse…", MinHeight = VisualTheme.ControlSmall };
    readonly Border dropZone = new()
    {
        AllowDrop = true, CornerRadius = new CornerRadius(VisualTheme.RadiusSmall),
        BorderThickness = new Thickness(1), Padding = new Thickness(10)
    };
    readonly TextBlock dropText = VisualTheme.Text("", 12);
    readonly Button selectFilesButton = new() { Content = "Select files", MinHeight = VisualTheme.ControlSmall };
    readonly Button selectFolderButton = new() { Content = "Select folder", MinHeight = VisualTheme.ControlSmall };
    readonly InfoBar pathNotice = new() { Severity = InfoBarSeverity.Warning, IsClosable = true, IsOpen = false };
    readonly TextBlock spaceText = VisualTheme.Meta("");
    readonly TextBlock queueSummary = VisualTheme.Meta("");
    readonly TextBlock queueEmpty = VisualTheme.Text("", 12);
    readonly ListView queueList = new()
    {
        SelectionMode = ListViewSelectionMode.Single, IsItemClickEnabled = true,
        Height = 108, HorizontalAlignment = HorizontalAlignment.Stretch
    };
    readonly Button refreshQueue = new() { Content = "Refresh queue", MinHeight = VisualTheme.ControlSmall };
    readonly List<QueueItem> queueItems = new();
    QueueItem selectedQueueItem;
    readonly List<string> explicitQueueFiles = new();
    readonly List<string> explicitDisplayFiles = new();
    int analysisGeneration;
    DispatcherTimer analysisDebounce;
    CancellationTokenSource analysisCancel;
    Task analysisWorkTask;
    bool analysisPending;
    bool suppressInputEvents;
    bool suppressQueueSelection;
    bool logPrefsHooked;
    bool closeInProgress;
    bool closeCompleted;
    bool closeScheduled;
    bool explicitSelectionDirty;
    bool settingsLocked;
    bool engineActive;
    bool startupAutoRestoreStarted;
    Task startupQueueTask;
    readonly List<string> startupExplicitFiles = new();
    readonly Stopwatch p13CloseWatch = new();
    string p13CloseReportPath = "";
    string p13CloseInput = "";
    string p13CloseOutput = "";
    string p13CloseSource = "";
    string p13CloseSourceHash = "";
    string p162CloseReportPath = "";
    readonly Stopwatch p162CloseWatch = new();
    bool p162CloseWasAnalyzing;

    // Conversion panel
    sealed class ProfileOption
    {
        public string Id = "";
        public EncoderProfileKind Kind;
        public string CustomId = "";
        public string Label = "";
    }
    readonly ComboBox profileSelector = new()
    {
        MinHeight = VisualTheme.ControlSmall, HorizontalAlignment = HorizontalAlignment.Stretch,
        MaxDropDownHeight = 320
    };
    readonly List<ProfileOption> profileOptions = new();
    readonly List<CustomConversionProfile> customProfiles = new();
    string selectedCustomId = "";
    bool customDirty;
    readonly Button saveProfileButton = new()
    {
        Content = "Save profile", MinHeight = VisualTheme.ControlSmall, Padding = new Thickness(10, 3, 10, 3)
    };
    readonly Button compressionToggle = new()
    {
        Content = "Hide compression options", MinHeight = 28, Padding = new Thickness(9, 2, 9, 2)
    };
    readonly ScrollViewer compressionOptionsScroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollMode = ScrollMode.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    readonly Grid compressionResizeHandle = new() { Height = 10 };
    bool compressionOptionsExpanded = true;
    double? compressionOptionsUserHeight;
    bool updatingCompressionToggle;
    readonly Border deleteConfirmPanel = new()
    {
        Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(VisualTheme.RadiusSmall),
        BorderThickness = new Thickness(1), Padding = new Thickness(9, 7, 9, 7),
        Background = VisualTheme.Inset, BorderBrush = VisualTheme.Warning
    };
    readonly Button confirmDelete = new() { Content = "Confirm deletion", MinHeight = 28 };
    readonly Button cancelDelete = new() { Content = "Cancel", MinHeight = 28 };
    readonly TextBlock deleteConfirmText = VisualTheme.Meta("");
    bool reportInProgress;
    int spaceUpdateGeneration;
    bool deleteConfirmedForSession;
    bool updatingDeleteUi;
    readonly TextBlock summaryTitle = VisualTheme.Label("");
    readonly TextBlock summaryText = VisualTheme.Text("", 12);
    readonly TextBlock summaryMedia = VisualTheme.Meta("");
    readonly TextBlock detectedText = VisualTheme.Meta("");
    readonly Border summaryBox = new()
    {
        CornerRadius = new CornerRadius(VisualTheme.RadiusSmall), BorderThickness = new Thickness(1),
        Padding = new Thickness(12, 10, 12, 10)
    };
    readonly InfoBar compatibilityNotice = new() { Severity = InfoBarSeverity.Warning, IsClosable = false, IsOpen = false };
    readonly InfoBar legacyWarning = new() { Severity = InfoBarSeverity.Warning, IsClosable = false, IsOpen = false };
    readonly StackPanel manualPanel = new() { Spacing = 10 };
    readonly Grid manualRow = new() { ColumnSpacing = 6 };
    readonly ComboBox manualPlatform = new()
    {
        ItemsSource = new[] { "Auto", "PS1", "PS2" }, SelectedIndex = 2, MinHeight = VisualTheme.ControlSmall
    };
    readonly ComboBox manualMedia = new()
    {
        ItemsSource = new[] { "Auto", "CD", "DVD" }, SelectedIndex = 0, MinHeight = VisualTheme.ControlSmall
    };
    readonly ComboBox manualVersion = new()
    {
        ItemsSource = new[] { "v5", "v4" }, SelectedIndex = 0, MinHeight = VisualTheme.ControlSmall
    };
    readonly CheckBox manualThreadsAuto = new() { Content = "Automatic threads", IsChecked = true };
    readonly NumberBox threads = new()
    {
        Minimum = 1, Maximum = Math.Max(1, MachineInfo.LogicalProcessors),
        Value = Math.Max(1, MachineInfo.LogicalProcessors),
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        MinHeight = VisualTheme.ControlSmall
    };
    readonly NumberBox cdHunk = new()
    {
        Value = 19584, Minimum = 2448, Maximum = 1048576, MinHeight = VisualTheme.ControlSmall,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
    };
    readonly NumberBox dvdHunk = new()
    {
        Value = 4096, Minimum = 2048, Maximum = 1048576, MinHeight = VisualTheme.ControlSmall,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
    };
    readonly StackPanel cdCodecs = new() { Spacing = 4 };
    readonly StackPanel dvdCodecs = new() { Spacing = 4 };
    readonly List<CheckBox> cdCodecChoices = new();
    readonly List<CheckBox> dvdCodecChoices = new();
    StackPanel manualCdGroup, manualDvdGroup;
    FrameworkElement cdHunkField, dvdHunkField;
    TextBlock manualV4Note;
    readonly CheckBox autoIdentify = new() { Content = "Identify games automatically", IsChecked = true, MinHeight = VisualTheme.ControlSmall };
    readonly CheckBox online = new() { Content = "Look up online information", IsChecked = true, MinHeight = VisualTheme.ControlSmall };
    readonly CheckBox loadCovers = new() { Content = "Load covers online", IsChecked = true, MinHeight = VisualTheme.ControlSmall };
    readonly CheckBox delete = new() { Content = "Delete source archive after verified success", IsChecked = false, MinHeight = VisualTheme.ControlSmall };
    readonly CheckBox saveCover = new() { Content = "Save game cover next to the CHD file", IsChecked = false, MinHeight = VisualTheme.ControlSmall };
    EncoderProfileKind selectedProfile = EncoderProfileKind.Ps2Performance;
    bool profileUserChosen;
    bool compatibilityBlocked;
    bool loadingPreferences;
    bool updatingManualUi;
    string preservedCdCodecs;
    string preservedDvdCodecs;
    string ignoredProgrammaticInput;

    // Game panel and memory-only session covers for optional sidecar saving
    readonly SessionCoverStore coverStore = new();
    readonly GamePanel game;
    CoverViewerWindow coverViewer;

    // Processing panel
    readonly Button start = new();
    readonly Button stop = new();
    readonly Button stopNow = new();
    readonly Button openOutput = new();
    readonly Button retryFailed = new() { Visibility = Visibility.Collapsed };
    readonly ModernProgressBar stage = new() { Minimum = 0, Maximum = 100 };
    readonly ModernProgressBar batch = new() { Minimum = 0, Maximum = 100 };
    readonly TextBlock status = VisualTheme.Text("Ready to start", 13, true);
    readonly TextBlock batchStatus = VisualTheme.Meta("0%");
    readonly TextBlock stagePercent = VisualTheme.Meta("0%");
    readonly TextBlock elapsed = VisualTheme.Text("00:00:00", 15, true);
    readonly TextBlock etaText = VisualTheme.Text("—", 15, true);
    readonly TextBlock speedText = VisualTheme.Text("— MiB/s", 12);
    readonly TextBlock currentStep = VisualTheme.Meta("");
    readonly TextBlock progressCounts = VisualTheme.Meta("");
    readonly WrapPanel actions = new() { HorizontalSpacing = 8, VerticalSpacing = 8 };
    readonly ProgressTracker progress = new();
    readonly List<long> activeRunSizes = new();

    // Telemetry
    readonly TextBlock cpu = VisualTheme.Text("Waiting…", 15, true);
    readonly TextBlock disk = VisualTheme.Text("Waiting…", 12);
    readonly TelemetryPanel telemetry = new();

    // P1.6.2: persistent technical analysis index + quiet-work state
    AnalysisIndex analysisIndex;
    Task runtimePreparationTask;
    bool runtimePrepared;
    Task selectionProbeTask;
    bool selectionProbeActive;
    bool workWasActive;
    bool idleLogged = true;

    // Pre-conversion selection probing (generation/cancellation guarded)
    CancellationTokenSource selectionProbeCancel;
    int selectionProbeGeneration;

    // Activity log
    ActivityLog activityLog;
    ActivityLogPanel logPanel;

    // Settings page
    readonly ComboBox language = new()
    {
        ItemsSource = new[] { "English", "Português (Brasil)" }, SelectedIndex = 0,
        MinHeight = VisualTheme.ControlSmall
    };
    readonly TextBox chdmanPath = new()
    {
        PlaceholderText = "Automatic (bundled)", MinHeight = VisualTheme.ControlSmall
    };
    readonly ComboBox extractionLimitCombo = new()
    {
        ItemsSource = new[] { "Auto", "64 MiB", "128 MiB", "256 MiB", "512 MiB" },
        SelectedIndex = 0, MinHeight = VisualTheme.ControlSmall
    };
    readonly ComboBox chdmanSelectionCombo = new()
    {
        MinHeight = VisualTheme.ControlSmall, HorizontalAlignment = HorizontalAlignment.Stretch
    };
    readonly List<string> chdmanPreferenceKeys = new();
    readonly TextBlock chdmanStatusText = VisualTheme.Meta("");
    readonly Button resetDefaults = new() { Content = "Reset defaults", MinHeight = VisualTheme.ControlSmall };
    bool updatingChdmanSelection;
    readonly SemaphoreSlim chdmanGate = new(1, 1);
    string stagedChdmanPath = "";
    string stagedChdmanPreference = "";
    ScrollViewer toolSettingsPage;

    // About page
    readonly Expander aboutChanges = new() { Header = "Changelog" };
    readonly TextBlock aboutChdman = new() { TextWrapping = TextWrapping.Wrap };
    readonly List<Button> helpButtons = new();

    // State
    AppPreferences preferences = new();
    bool running;
    volatile bool stopRequested;
    bool cancelRequested;
    bool closed;
    string activity = "Waiting";
    string defaultOutput = "";
    bool startupFresh;
    bool startupHadPreferences;
    string startupInput = "", startupOutput = "", startupProfile = "";
    int startupMissingPaths;
    int currentEntryIndex;
    int lastBatchDone;
    int lastBatchTotal;
    readonly HashSet<string> failedQueuePaths = new(StringComparer.OrdinalIgnoreCase);
    bool retryRunActive;
    bool updatingExtractionLimitItems;
    List<string> savedExplicitQueueFiles;
    List<string> savedExplicitDisplayFiles;
    int runEntryIndex = -1;
    int reportedRunIndex = -1;
    readonly object retryTrackLock = new();
    List<string> activeRunPaths = new();
    long currentEntrySize;
    long queuedTotalSize;
    string activeProfileLabel = "", activeVariantLabel = "", currentFile = "";
    readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingReports = new();
    int reportScheduled;
    readonly Stopwatch clock = new();
    readonly SystemPerformance performance = new();
    readonly DispatcherTimer timer = new();
    bool sampling;
    int layoutMode = -1;
    double logHeight = 180;
    bool logAutoSize = true;
    bool logMaximized;
    double logSavedHeight;
    bool? lastHeaderCompact;
    string pendingPreferenceError = "";
    string pendingPreferenceInfo = "";
}
