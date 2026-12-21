using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

sealed record GameLookupPolicy(bool AutoIdentify, bool Online, bool Covers)
{
    public static readonly GameLookupPolicy None = new(false, false, false);
}

/// <summary>Native accessible game facts panel with proportional cover, local
/// technical facts, on-demand online metadata and a discrete retry/search action.</summary>
sealed class GamePanel : Grid, IDisposable
{
    static readonly TimeSpan SelectionDebounce = TimeSpan.FromMilliseconds(300);

    readonly Border coverHost;
    readonly Image coverImage;
    readonly StackPanel coverPlaceholder;
    readonly TextBlock titleText;
    readonly Border statusBadge;
    readonly TextBlock statusText;
    readonly FontIcon statusIcon;
    readonly TextBlock secondaryText;
    readonly TextBlock lookupText;
    readonly Button retryButton;
    readonly Grid titleSearchRow;
    readonly TextBox titleSearchBox;
    readonly Button searchTitleButton;
    readonly Dictionary<string, TextBlock> values = new();
    readonly LookupSession lookupSession = new();
    readonly CancellationTokenSource lifetime = new();
    readonly SessionCoverStore coverStore;

    GameInfo current = new() { Status = "Waiting for input", Title = "Waiting for input" };
    byte[] cover;
    GameLookupPolicy activePolicy = GameLookupPolicy.None;
    GameMetadata appliedMetadata;
    CoverResult appliedCover;
    string activeKey = "";
    string metadataStatusKey = "";
    string coverStatusKey = "";
    string manualDetailKey = "";
    string manualDetailRaw = "";
    string lastLookupTitleOverride = "";
    bool querying;
    bool coverLoading;
    bool disposed;
    int lookupAttempt;
    CancellationTokenSource coverCancel;
    int coverRenderRequest;
    byte[] coverRenderRequested;
    byte[] renderedCover;

    public string BrowserStatus => "Native";
    public event Action CoverActivated;
    public event Action<string, LogSeverity> ActivityReported;
    public event Action WorkStateChanged;
    public bool Busy => querying || coverLoading;

    void Report(string text, LogSeverity severity)
    {
        try { ActivityReported?.Invoke(text, severity); } catch (Exception) { }
    }

    void NotifyWorkState()
    {
        try { WorkStateChanged?.Invoke(); } catch (Exception) { }
    }

    // Only file names (never directory paths) may provide a serial hint; paths such
    // as a temporary folder "work-12345" can otherwise masquerade as a serial.
    internal static string FilenameSerialText(string image, string source)
    {
        string imageName = "", sourceName = "";
        try { imageName = Path.GetFileName(image ?? ""); } catch (Exception) { }
        try { sourceName = Path.GetFileName(source ?? ""); } catch (Exception) { }
        return imageName + " " + sourceName;
    }

    public GamePanel(SessionCoverStore coverStore = null)
    {
        this.coverStore = coverStore;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        coverHost = new Border
        {
            Height = 160, CornerRadius = new CornerRadius(10),
            Background = VisualTheme.Inset, BorderBrush = VisualTheme.Outline,
            BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var coverGrid = new Grid();
        coverImage = new Image { Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(coverImage, Localization.T("Game cover"));
        coverPlaceholder = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 5
        };
        var disc = new Grid { Width = 42, Height = 42, HorizontalAlignment = HorizontalAlignment.Center };
        disc.Children.Add(new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(21),
            BorderBrush = VisualTheme.AccentSoft, Background = VisualTheme.SurfaceHigh,
            BorderThickness = new Thickness(5)
        });
        disc.Children.Add(new Border
        {
            Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
            BorderBrush = VisualTheme.Accent, BorderThickness = new Thickness(2),
            Background = VisualTheme.Inset
        });
        coverPlaceholder.Children.Add(disc);
        var placeholderTitle = VisualTheme.Text(Localization.T("Cover unavailable"), 12, true);
        placeholderTitle.HorizontalAlignment = HorizontalAlignment.Center;
        placeholderTitle.Foreground = VisualTheme.Muted;
        coverPlaceholder.Children.Add(placeholderTitle);
        var placeholderHint = VisualTheme.Meta(Localization.T("Select a game to preview its cover."));
        placeholderHint.HorizontalAlignment = HorizontalAlignment.Center;
        placeholderHint.TextAlignment = TextAlignment.Center;
        coverPlaceholder.Children.Add(placeholderHint);
        coverGrid.Children.Add(coverImage);
        coverGrid.Children.Add(coverPlaceholder);
        coverHost.Child = coverGrid;
        coverHost.Tapped += (_, _) =>
        {
            if (cover is { Length: > 0 }) CoverActivated?.Invoke();
        };
        AutomationProperties.SetName(coverHost, Localization.T("Game cover"));
        AutomationProperties.SetHelpText(coverHost, Localization.T("Open enlarged cover and details"));
        ToolTipService.SetToolTip(coverHost, Localization.T("Open enlarged cover and details"));
        Children.Add(coverHost);
        SizeChanged += (_, _) => UpdateCoverSize();
        UpdateCoverSize();

        titleText = VisualTheme.Text(Localization.T("Waiting for input"), 15, true);
        titleText.Margin = new Thickness(0, 7, 0, 3);
        titleText.MaxLines = 2;
        titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(titleText, 1);
        Children.Add(titleText);

        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        statusBadge = new Border
        {
            Background = VisualTheme.AccentSoft, CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 2, 8, 2)
        };
        statusText = VisualTheme.Text(Localization.T("Waiting for input"), 10.5, true);
        statusText.Foreground = VisualTheme.Accent;
        statusText.VerticalAlignment = VerticalAlignment.Center;
        statusIcon = AppIcons.Create(AppGlyph.Info, AppIcons.SizeSmall, VisualTheme.Accent);
        var statusContent = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        statusContent.Children.Add(statusIcon);
        statusContent.Children.Add(statusText);
        statusBadge.Child = statusContent;
        statusRow.Children.Add(statusBadge);
        Grid.SetRow(statusRow, 2);
        statusRow.Margin = new Thickness(0, 0, 0, 6);
        Children.Add(statusRow);

        var facts = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        facts.ColumnDefinitions.Add(new ColumnDefinition());
        facts.ColumnDefinitions.Add(new ColumnDefinition());
        string[] keys =
        {
            "Serial", "Platform", "Region", "Media type", "Original format", "Original size", "CHD size", "Savings"
        };
        int factRows = (keys.Length + 1) / 2;
        for (int r = 0; r < factRows; r++)
            facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(facts, 3);
        for (int i = 0; i < keys.Length; i++)
        {
            var cell = new Border
            {
                Background = VisualTheme.Inset, BorderBrush = VisualTheme.Outline,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 4, 7, 4)
            };
            var stack = new StackPanel { Spacing = 1 };
            var label = VisualTheme.Label(Localization.T(keys[i]));
            var value = VisualTheme.Text("—", 12, true);
            value.MaxLines = 1;
            value.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(label);
            stack.Children.Add(value);
            cell.Child = stack;
            Grid.SetRow(cell, i / 2);
            Grid.SetColumn(cell, i % 2);
            facts.Children.Add(cell);
            values[keys[i]] = value;
        }
        Children.Add(facts);

        secondaryText = VisualTheme.Meta("");
        secondaryText.TextWrapping = TextWrapping.Wrap;
        secondaryText.Margin = new Thickness(0, 6, 0, 0);
        secondaryText.Visibility = Visibility.Collapsed;
        Grid.SetRow(secondaryText, 4);
        Children.Add(secondaryText);

        var lookupRow = new Grid { ColumnSpacing = 6, Margin = new Thickness(0, 5, 0, 0) };
        lookupRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lookupRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lookupText = VisualTheme.Meta("");
        lookupText.TextWrapping = TextWrapping.Wrap;
        lookupText.VerticalAlignment = VerticalAlignment.Center;
        lookupRow.Children.Add(lookupText);
        retryButton = new Button
        {
            Content = Localization.T("Retry"), MinHeight = 26, Padding = new Thickness(7, 2, 7, 2),
            Visibility = Visibility.Collapsed
        };
        VisualTheme.Secondary(retryButton);
        retryButton.Click += async (_, _) => await RetryAsync();
        AutomationProperties.SetName(retryButton, Localization.T("Retry online lookup"));
        AutomationProperties.SetHelpText(retryButton, Localization.T("Try the online lookup for the selected game again."));
        ToolTipService.SetToolTip(retryButton, Localization.T("Try the online lookup for the selected game again."));
        Grid.SetColumn(retryButton, 1);
        lookupRow.Children.Add(retryButton);
        Grid.SetRow(lookupRow, 5);
        Children.Add(lookupRow);

        titleSearchRow = new Grid { ColumnSpacing = 6, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        titleSearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleSearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleSearchBox = new TextBox
        {
            PlaceholderText = Localization.T("Title to search"),
            MinHeight = 28, FontSize = 12
        };
        AutomationProperties.SetName(titleSearchBox, Localization.T("Title to search"));
        titleSearchRow.Children.Add(titleSearchBox);
        titleSearchBox.TextChanged += (_, _) =>
        {
            if (lastLookupTitleOverride.Length > 0)
                lastLookupTitleOverride = titleSearchBox.Text ?? "";
        };
        searchTitleButton = new Button
        {
            Content = Localization.T("Search by title"), MinHeight = 28, Padding = new Thickness(8, 2, 8, 2)
        };
        VisualTheme.Secondary(searchTitleButton);
        searchTitleButton.Click += async (_, _) => await SearchByTitleAsync();
        AutomationProperties.SetName(searchTitleButton, Localization.T("Search by title"));
        Grid.SetColumn(searchTitleButton, 1);
        titleSearchRow.Children.Add(searchTitleButton);
        Grid.SetRow(titleSearchRow, 6);
        Children.Add(titleSearchRow);

        Render();
    }

    void UpdateCoverSize()
    {
        double width = ActualWidth > 0 ? ActualWidth : 300;
        coverHost.Height = Math.Clamp(width * 0.44, 132, 236);
    }

    public void Reset()
    {
        if (disposed) return;
        lookupSession.Cancel();
        CancelCover();
        generationState();
        current = new GameInfo { Status = "Waiting for input", Title = "Waiting for input" };
        Render();
    }

    void generationState()
    {
        activeKey = "";
        activePolicy = GameLookupPolicy.None;
        appliedMetadata = null;
        appliedCover = null;
        cover = null;
        metadataStatusKey = "";
        coverStatusKey = "";
        manualDetailKey = "";
        manualDetailRaw = "";
        lastLookupTitleOverride = "";
        titleSearchBox.Text = "";
        querying = false;
        coverLoading = false;
        lookupAttempt++;
        NotifyWorkState();
    }

    public void RefreshLanguage() => Render();

    public async Task UpdateAsync(GameInfo info, bool ps2, GameLookupPolicy policy = null,
        bool forceRefresh = false)
    {
        if (disposed || info == null) return;
        policy ??= GameLookupPolicy.None;
        if (forceRefresh)
        {
            lookupSession.Cancel();
            CancelCover();
            activeKey = "";
        }
        string serial = SerialNormalizer.Normalize(info.Serial);
        if (serial.Length == 0) serial = SerialNormalizer.Normalize(info.OriginalSerial);
        if (serial.Length == 0) serial = SerialNormalizer.Normalize(FilenameSerialText(info.Image, info.Source));
        string platform = info.System is "PS1" or "PS2" ? info.System : "";
        string identity = platform.Length > 0
            ? platform + "|" + (serial.Length > 0 ? "S:" + serial : "T:" + TitleNormalizer.Key(info.Title))
            : "X|" + (serial.Length > 0 ? "S:" + serial : "T:" + TitleNormalizer.Key(info.Title));
        string key = identity + "|" + (info.Source ?? "");
        bool keyChanged = forceRefresh || !string.Equals(key, activeKey, StringComparison.Ordinal);
        if (keyChanged)
        {
            lookupSession.Cancel();
            CancelCover();
            activeKey = key;
            activePolicy = policy;
            appliedMetadata = null;
            appliedCover = null;
            cover = null;
            metadataStatusKey = "";
            coverStatusKey = "";
            manualDetailKey = "";
            manualDetailRaw = "";
            lastLookupTitleOverride = "";
            titleSearchBox.Text = "";
            querying = false;
            coverLoading = false;
            lookupAttempt++;
            info.Serial = serial;
            if (info.OriginalSerial.Length == 0 && serial.Length > 0) info.OriginalSerial = serial;
            current = info;
            if (policy.Online && policy.Covers && coverStore != null)
            {
                var cached = coverStore.Find(serial, platform)
                    ?? coverStore.Find(info.OriginalSerial, platform);
                if (cached != null && cached.Bytes.Length > 0)
                {
                    cover = cached.Bytes;
                    appliedCover = new CoverResult
                    {
                        Status = CoverStatus.Loaded, Bytes = cached.Bytes, Provider = cached.Provider,
                        Url = cached.Url, Width = cached.Width, Height = cached.Height, FromCache = true
                    };
                    current.CoverProvider = cached.Provider;
                    current.CoverUrl = cached.Url;
                }
            }
            Render();
            if (policy.Online && platform.Length > 0 && (serial.Length > 0 || TitleNormalizer.Key(info.Title).Length > 0))
            {
                if (policy.AutoIdentify)
                    _ = RunLookupAsync(false, SelectionDebounce, null);
                else
                    Render();
            }
            else if (!policy.Online)
            {
                metadataStatusKey = "Online lookup disabled";
                current.MetadataStatus = metadataStatusKey;
                Render();
            }
            NotifyWorkState();
            return;
        }

        bool wasDisabled = metadataStatusKey == "Online lookup disabled";
        activePolicy = policy;
        if (appliedMetadata != null) ApplyMetadataFields(info, appliedMetadata, true);
        if (appliedCover != null)
        {
            info.CoverProvider = appliedCover.Provider;
            info.CoverUrl = appliedCover.Url;
        }
        info.Serial = serial.Length > 0 ? serial : current.Serial;
        info.MetadataStatus = metadataStatusKey;
        info.CoverStatus = coverStatusKey;
        info.MetadataProvider = current.MetadataProvider;
        info.MetadataUrl = current.MetadataUrl;
        info.MetadataConfidence = current.MetadataConfidence;
        current = info;
        if (!policy.Online)
        {
            lookupAttempt++;
            lookupSession.Cancel();
            CancelCover();
            querying = false;
            coverLoading = false;
            appliedCover = null;
            cover = null;
            coverStatusKey = "";
            metadataStatusKey = "Online lookup disabled";
            manualDetailKey = "";
            manualDetailRaw = "";
            lastLookupTitleOverride = "";
            titleSearchBox.Text = "";
            current.MetadataStatus = metadataStatusKey;
            current.CoverStatus = "";
            Render();
            return;
        }
        if (wasDisabled)
        {
            metadataStatusKey = "";
            current.MetadataStatus = "";
        }
        if (!policy.Covers)
        {
            // Disabling online covers cancels/discards any in-flight or shown
            // cover so a late response cannot apply after the option is off.
            CancelCover();
            coverLoading = false;
            appliedCover = null;
            cover = null;
            coverStatusKey = "";
            current.CoverStatus = "";
            current.CoverProvider = "";
            current.CoverUrl = "";
        }
        if (!policy.AutoIdentify && appliedMetadata == null && !querying && metadataStatusKey.Length == 0)
        {
            Render();
            NotifyWorkState();
            return;
        }
        if (policy.AutoIdentify && appliedMetadata == null && !querying && metadataStatusKey.Length == 0)
        {
            Render();
            _ = RunLookupAsync(false, SelectionDebounce, null);
            return;
        }
        if (policy.Covers && appliedCover == null && coverStatusKey.Length == 0
            && !coverLoading && appliedMetadata != null && !querying)
        {
            Render();
            _ = LoadCoverForCurrentAsync(lookupSession.Generation);
            return;
        }
        Render();
        NotifyWorkState();
    }

    static void ApplyMetadataFields(GameInfo info, GameMetadata metadata, bool overwriteTitle)
    {
        if (!string.IsNullOrWhiteSpace(metadata.Title) && (overwriteTitle || string.IsNullOrWhiteSpace(info.Title)))
            info.Title = metadata.Title;
        if (!string.IsNullOrWhiteSpace(metadata.Serial) && SerialNormalizer.IsCanonical(metadata.Serial))
            info.Serial = metadata.Serial;
        if (!string.IsNullOrWhiteSpace(metadata.Platform) && info.System.Length == 0)
            info.System = metadata.Platform;
        if (!string.IsNullOrWhiteSpace(metadata.Region)) info.Region = metadata.Region;
        if (!string.IsNullOrWhiteSpace(metadata.MediaType) && info.Type.Length == 0) info.Type = metadata.MediaType;
        if (!string.IsNullOrWhiteSpace(metadata.ReleaseDate)) info.ReleaseDate = metadata.ReleaseDate;
        if (!string.IsNullOrWhiteSpace(metadata.Year)) info.Year = metadata.Year;
        if (!string.IsNullOrWhiteSpace(metadata.Developer)) info.Developer = metadata.Developer;
        if (!string.IsNullOrWhiteSpace(metadata.Publisher)) info.Publisher = metadata.Publisher;
        if (!string.IsNullOrWhiteSpace(metadata.Languages)) info.Languages = metadata.Languages;
        if (!string.IsNullOrWhiteSpace(metadata.Revision)) info.Revision = metadata.Revision;
        if (!string.IsNullOrWhiteSpace(metadata.DiscNumber)) info.DiscNumber = metadata.DiscNumber;
        if (!string.IsNullOrWhiteSpace(metadata.Genre)) info.Genre = metadata.Genre;
        if (!string.IsNullOrWhiteSpace(metadata.Provider)) info.MetadataProvider = metadata.Provider;
        if (!string.IsNullOrWhiteSpace(metadata.SourceUrl)) info.MetadataUrl = metadata.SourceUrl;
        if (!string.IsNullOrWhiteSpace(metadata.Confidence)) info.MetadataConfidence = metadata.Confidence;
        if (!string.IsNullOrWhiteSpace(metadata.CoverUrl)) info.CoverUrl = metadata.CoverUrl;
    }

    void CancelCover()
    {
        var source = coverCancel;
        coverCancel = null;
        if (source != null)
        {
            // Cancel only; LoadCoverForCurrentAsync owns disposal in its finally
            // block after the transport has unwound (avoids CTS disposal races).
            try { source.Cancel(); } catch (Exception) { }
        }
        coverLoading = false;
    }

    public Task RetryAsync()
    {
        if (disposed || querying) return Task.CompletedTask;
        if (!activePolicy.Online) return Task.CompletedTask;
        if (appliedMetadata != null && cover == null && activePolicy.Covers && !coverLoading)
            return LoadCoverForCurrentAsync(lookupSession.Generation);
        return RunLookupAsync(true, TimeSpan.Zero,
            lastLookupTitleOverride.Length > 0 ? lastLookupTitleOverride : null);
    }

    async Task SearchByTitleAsync()
    {
        if (disposed || querying || !activePolicy.Online) return;
        string text = titleSearchBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(text)) return;
        lastLookupTitleOverride = text.Trim();
        await RunLookupAsync(true, TimeSpan.Zero, text.Trim());
    }

    async Task RunLookupAsync(bool manual, TimeSpan debounce, string titleOverride)
    {
        if (disposed || querying) return;
        if (!activePolicy.Online) return;
        lastLookupTitleOverride = titleOverride ?? "";
        string platform = current.System is "PS1" or "PS2" ? current.System : "";
        if (platform.Length == 0) return;
        string serial = titleOverride == null ? SerialNormalizer.Normalize(current.Serial) : "";
        string title = titleOverride ?? current.Title;
        if (serial.Length == 0 && TitleNormalizer.Key(title).Length == 0) return;
        CancelCover();
        int attempt = ++lookupAttempt;
        querying = true;
        coverStatusKey = "";
        current.CoverStatus = "";
        metadataStatusKey = "Querying online…";
        current.MetadataStatus = metadataStatusKey;
        manualDetailKey = "";
        manualDetailRaw = "";
        Report(Localization.T("Consulting metadata: ") + (serial.Length > 0 ? serial : title),
            LogSeverity.Step);
        Render();
        NotifyWorkState();
        var query = new GameQuery(serial, platform, title, current.Region);
        try
        {
            var outcome = await lookupSession.RunAsync(
                token => OnlineServices.Metadata.LookupAsync(query, token), debounce);
            if (disposed || attempt != lookupAttempt || !lookupSession.IsCurrent(outcome.Generation)) return;
            querying = false;
            ApplyLookupResult(outcome.Result, manual);
        }
        catch (OperationCanceledException)
        {
            if (disposed || attempt != lookupAttempt) return;
            querying = false;
            Report(Localization.T("Lookup cancelled."), LogSeverity.Info);
            Render();
        }
        catch (Exception ex)
        {
            if (disposed || attempt != lookupAttempt) return;
            querying = false;
            metadataStatusKey = "Service temporarily unavailable";
            manualDetailKey = "";
            manualDetailRaw = ex.Message;
            current.MetadataStatus = metadataStatusKey;
            Report(Localization.T("Metadata result: ") + Localization.T(metadataStatusKey)
                + DetailSuffix(ex.Message), LogSeverity.Error);
            Render();
        }
        finally
        {
            if (!disposed && attempt == lookupAttempt) NotifyWorkState();
        }
    }

    void ApplyLookupResult(LookupResult result, bool manual)
    {
        if (disposed || result == null) return;
        int generation = lookupSession.Generation;
        metadataStatusKey = result.Status switch
        {
            LookupStatus.Identified or LookupStatus.IdentifiedTitle => "Game identified",
            LookupStatus.Approximate => "Approximate match — not confirmed",
            LookupStatus.Ambiguous => "Ambiguous result",
            LookupStatus.NotFound => "Game not found online",
            LookupStatus.Offline => "No internet connection",
            LookupStatus.Timeout => "Service temporarily unavailable",
            LookupStatus.RateLimited => "Rate limit reached",
            LookupStatus.Unavailable => "Service temporarily unavailable",
            LookupStatus.InvalidResponse => "Invalid response from service",
            LookupStatus.Disabled => "Online lookup disabled",
            _ => "Service temporarily unavailable"
        };
        current.MetadataStatus = metadataStatusKey;
        current.Lookup = metadataStatusKey;
        manualDetailKey = "";
        manualDetailRaw = "";
        if (result.Metadata != null && result.Status is LookupStatus.Identified or LookupStatus.IdentifiedTitle)
        {
            appliedMetadata = result.Metadata;
            ApplyMetadataFields(current, result.Metadata, true);
            current.Serial = result.Metadata.Serial;
            current.MetadataProvider = result.Metadata.Provider;
            current.MetadataUrl = result.Metadata.SourceUrl;
            current.MetadataConfidence = result.Metadata.Confidence;
            if (result.Status == LookupStatus.IdentifiedTitle)
                manualDetailKey = "Title match";
        }
        else if (result.Status == LookupStatus.Approximate && result.Metadata != null)
        {
            appliedMetadata = null;
            manualDetailKey = "Approximate candidate";
            manualDetailRaw = result.Metadata.Title + " (" + result.Metadata.Serial + ")";
        }
        else if (result.Status == LookupStatus.Ambiguous)
        {
            appliedMetadata = null;
            manualDetailKey = "Ambiguous candidates";
            manualDetailRaw = result.Candidates.Count > 0
                ? string.Join("; ", result.Candidates.Take(3).Select(c =>
                    c.Title + " [" + c.Serial + (c.Region.Length > 0 ? " · " + c.Region : "") + "]"))
                : result.Detail;
        }
        else if (result.Status == LookupStatus.NotFound)
        {
            appliedMetadata = null;
        }
        else if (result.Status is LookupStatus.Offline or LookupStatus.Timeout
            or LookupStatus.Unavailable or LookupStatus.RateLimited or LookupStatus.InvalidResponse)
        {
            appliedMetadata = null;
        }
        current.MetadataStatus = metadataStatusKey;
        Report(Localization.T("Metadata result: ") + Localization.T(metadataStatusKey)
            + DetailSuffix(result.Detail),
            metadataStatusKey switch
            {
                "Game identified" => LogSeverity.Success,
                "Approximate match — not confirmed" or "Ambiguous result"
                    or "Game not found online" or "Rate limit reached" => LogSeverity.Warning,
                "Service temporarily unavailable" or "Invalid response from service"
                    or "No internet connection" => LogSeverity.Warning,
                _ => LogSeverity.Info
            });
        Render();
        bool localSerialValid = SerialNormalizer.IsCanonical(SerialNormalizer.Normalize(current.OriginalSerial))
            || SerialNormalizer.IsCanonical(SerialNormalizer.Normalize(current.Serial));
        bool coverEligible = activePolicy.Covers && activePolicy.Online
            && (current.System == "PS1" || current.System == "PS2")
            && result.Status is LookupStatus.Identified or LookupStatus.IdentifiedTitle
                or LookupStatus.NotFound or LookupStatus.Unavailable or LookupStatus.RateLimited
                or LookupStatus.InvalidResponse;
        bool serialAvailable = appliedMetadata != null && SerialNormalizer.IsCanonical(appliedMetadata.Serial)
            || localSerialValid;
        if (coverEligible && serialAvailable)
            _ = LoadCoverForCurrentAsync(generation);
    }

    async Task LoadCoverForCurrentAsync(int generation)
    {
        if (disposed || coverLoading) return;
        string platform = current.System is "PS1" or "PS2" ? current.System : "";
        if (platform.Length == 0) return;
        string serial = appliedMetadata != null && SerialNormalizer.IsCanonical(appliedMetadata.Serial)
            ? appliedMetadata.Serial : SerialNormalizer.Normalize(current.OriginalSerial);
        if (!SerialNormalizer.IsCanonical(serial)) serial = SerialNormalizer.Normalize(current.Serial);
        if (!SerialNormalizer.IsCanonical(serial)) return;
        string providerCoverUrl = appliedMetadata != null && appliedMetadata.Confidence != "approximate"
            ? appliedMetadata.CoverUrl : "";
        CancelCover();
        var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        coverCancel = source;
        coverLoading = true;
        coverStatusKey = "";
        current.CoverStatus = "";
        Report(Localization.T("Loading cover: ") + serial, LogSeverity.Step);
        Render();
        NotifyWorkState();
        try
        {
            var result = await OnlineServices.Covers.LoadAsync(serial, platform, providerCoverUrl, source.Token);
            if (disposed || !ReferenceEquals(coverCancel, source) || source.IsCancellationRequested
                || generation != lookupSession.Generation || !activePolicy.Covers || !activePolicy.Online)
                return;
            coverLoading = false;
            if (result != null && result.Status == CoverStatus.Loaded && result.Bytes is { Length: > 0 })
            {
                Report(Localization.T("Cover loaded."), LogSeverity.Success);
                appliedCover = result;
                cover = result.Bytes;
                var coverSerials = new List<string>();
                void AddStoreSerial(string value)
                {
                    if (!SerialNormalizer.IsCanonical(value)) return;
                    string normalized = SerialNormalizer.Normalize(value);
                    if (normalized.Length > 0
                        && !coverSerials.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                        coverSerials.Add(normalized);
                }
                AddStoreSerial(serial);
                AddStoreSerial(current.Serial);
                AddStoreSerial(current.OriginalSerial);
                if (appliedMetadata != null) AddStoreSerial(appliedMetadata.Serial);
                if (coverSerials.Count == 0) AddStoreSerial(serial);
                foreach (string keySerial in coverSerials)
                    coverStore?.Store(keySerial, platform, result);
                current.CoverProvider = result.Provider;
                current.CoverUrl = result.Url;
                coverStatusKey = "";
            }
            else
            {
                coverStatusKey = "Cover unavailable";
                Report(Localization.T("Cover unavailable.") + DetailSuffix(result?.Detail),
                    LogSeverity.Warning);
            }
            current.CoverStatus = coverStatusKey;
            Render();
        }
        catch (OperationCanceledException)
        {
            if (disposed || !ReferenceEquals(coverCancel, source) || source.IsCancellationRequested
                || generation != lookupSession.Generation || !activePolicy.Covers || !activePolicy.Online)
                return;
            coverLoading = false;
            coverStatusKey = "Cover unavailable";
            current.CoverStatus = coverStatusKey;
            Report(Localization.T("Cover unavailable."), LogSeverity.Warning);
            Render();
        }
        catch (Exception ex)
        {
            if (disposed || !ReferenceEquals(coverCancel, source) || source.IsCancellationRequested
                || generation != lookupSession.Generation || !activePolicy.Covers || !activePolicy.Online)
                return;
            coverLoading = false;
            coverStatusKey = "Cover unavailable";
            current.CoverStatus = coverStatusKey;
            Report(Localization.T("Cover unavailable.") + DetailSuffix(ex.Message), LogSeverity.Warning);
            Render();
        }
        finally
        {
            if (ReferenceEquals(coverCancel, source))
            {
                coverCancel = null;
                coverLoading = false;
            }
            try { source.Dispose(); } catch (Exception) { }
            if (!disposed) NotifyWorkState();
        }
    }

    void Render()
    {
        if (disposed) return;
        string title = string.IsNullOrWhiteSpace(current.Title) ? Localization.T("Waiting for input") : current.Title;
        titleText.Text = title;
        statusText.Text = Localization.T(current.Status);
        statusBadge.Background = VisualTheme.AccentSoft;
        statusText.Foreground = VisualTheme.Accent;
        AppGlyph statusGlyph = AppGlyph.Info;
        SolidColorBrush statusBrush = VisualTheme.Accent;
        switch ((current.Status ?? "").ToUpperInvariant())
        {
            case "COMPLETED":
                statusGlyph = AppGlyph.Success;
                statusBrush = VisualTheme.Success;
                break;
            case "ERROR":
                statusGlyph = AppGlyph.Error;
                statusBrush = VisualTheme.DangerText;
                break;
            case "CANCELLED":
            case "ALREADY EXISTS":
            case "INVALID":
                statusGlyph = AppGlyph.Warning;
                statusBrush = VisualTheme.Warning;
                break;
            case "PROCESSING":
            case "EXTRACTING":
            case "IDENTIFYING":
                statusGlyph = AppGlyph.Processing;
                statusBrush = VisualTheme.Accent;
                break;
        }
        statusIcon.Glyph = char.ConvertFromUtf32((int)statusGlyph);
        statusIcon.Foreground = statusBrush;
        statusText.Foreground = statusBrush;
        if (cover is { Length: > 0 and <= CoverImageValidator.MaxBytes })
        {
            if (!ReferenceEquals(renderedCover, cover) && !ReferenceEquals(coverRenderRequested, cover))
            {
                coverRenderRequested = cover;
                int request = ++coverRenderRequest;
                _ = SetCoverAsync(cover, request);
            }
        }
        else
        {
            coverRenderRequest++;
            coverRenderRequested = null;
            renderedCover = null;
            coverImage.Visibility = Visibility.Collapsed;
            coverPlaceholder.Visibility = Visibility.Visible;
        }
        values["Serial"].Text = Available(current.Serial);
        values["Platform"].Text = Available(current.System);
        values["Region"].Text = Available(current.Region);
        values["Media type"].Text = Available(current.Type);
        values["Original format"].Text = Available(current.SourceFormat);
        values["Original size"].Text = Size(current.SourceSize);
        values["CHD size"].Text = current.CurrentSize > 0 ? Size(current.CurrentSize) : "—";
        values["Savings"].Text = Savings(current.SourceSize, current.CurrentSize);

        var secondary = new List<string>();
        if (!string.IsNullOrWhiteSpace(current.ReleaseDate))
            secondary.Add(Localization.T("Released") + ": " + current.ReleaseDate);
        else if (!string.IsNullOrWhiteSpace(current.Year))
            secondary.Add(Localization.T("Year") + ": " + current.Year);
        if (!string.IsNullOrWhiteSpace(current.Developer))
            secondary.Add(Localization.T("Developer") + ": " + current.Developer.TrimEnd('.'));
        if (!string.IsNullOrWhiteSpace(current.Publisher))
            secondary.Add(Localization.T("Publisher") + ": " + current.Publisher.TrimEnd('.'));
        if (!string.IsNullOrWhiteSpace(current.Languages))
            secondary.Add(Localization.T("Languages") + ": " + current.Languages);
        if (!string.IsNullOrWhiteSpace(current.Revision))
            secondary.Add(Localization.T("Revision") + ": " + current.Revision);
        if (!string.IsNullOrWhiteSpace(current.DiscNumber))
            secondary.Add(Localization.T("Disc") + ": " + current.DiscNumber);
        if (!string.IsNullOrWhiteSpace(current.Genre))
            secondary.Add(Localization.T("Genre") + ": " + current.Genre.TrimEnd('.'));
        if (!string.IsNullOrWhiteSpace(current.MetadataProvider))
            secondary.Add(Localization.T("Source") + ": " + current.MetadataProvider);
        secondaryText.Text = string.Join(" · ", secondary);
        secondaryText.Visibility = secondary.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var lookup = new List<string>();
        if (metadataStatusKey.Length > 0) lookup.Add(Localization.T(metadataStatusKey));
        if (manualDetailKey.Length > 0)
            lookup.Add(manualDetailRaw.Length > 0
                ? Localization.T(manualDetailKey) + ": " + manualDetailRaw
                : Localization.T(manualDetailKey));
        else if (manualDetailRaw.Length > 0)
            lookup.Add(manualDetailRaw);
        if (coverStatusKey.Length > 0) lookup.Add(Localization.T(coverStatusKey));
        lookupText.Text = string.Join(" · ", lookup);
        lookupText.Visibility = lookup.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        bool failed = metadataStatusKey is "No internet connection" or "Service temporarily unavailable"
            or "Rate limit reached" or "Invalid response from service";
        bool approximate = metadataStatusKey == "Approximate match — not confirmed";
        bool ambiguousOrMissing = metadataStatusKey is "Ambiguous result" or "Game not found online"
            or "Approximate match — not confirmed";
        bool manualMode = activePolicy.Online && !activePolicy.AutoIdentify && appliedMetadata == null
            && (metadataStatusKey is "" or "Online lookup disabled");
        bool coverFailed = appliedMetadata != null && cover == null && activePolicy.Covers
            && !coverLoading && coverStatusKey.Length > 0;
        bool showRetry = activePolicy.Online && !querying
            && (failed || manualMode || coverFailed || approximate)
            && (current.System is "PS1" or "PS2");
        retryButton.Visibility = showRetry ? Visibility.Visible : Visibility.Collapsed;
        string retryLabel = manualMode && !failed && !coverFailed && !approximate
            ? Localization.T("Look up") : Localization.T("Retry");
        retryButton.Content = retryLabel;
        AutomationProperties.SetName(retryButton, retryLabel + " — " + Localization.T("Online game information"));
        titleSearchRow.Visibility = activePolicy.Online && !querying && ambiguousOrMissing
            && (current.System is "PS1" or "PS2") ? Visibility.Visible : Visibility.Collapsed;
        if (titleSearchRow.Visibility == Visibility.Visible && titleSearchBox.Text.Length == 0)
            titleSearchBox.Text = TitleNormalizer.CleanInputTitle(current.Title);
        searchTitleButton.IsEnabled = !querying;
    }

    static string DetailSuffix(string detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return "";
        string clean = detail.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length > 240) clean = clean[..240] + "…";
        return clean.Length == 0 ? "" : " — " + clean;
    }

    static string Available(string value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    static string Size(long bytes) => bytes > 0
        ? (bytes / 1048576d).ToString("N2", Localization.IsPortuguese
            ? CultureInfo.GetCultureInfo("pt-BR") : CultureInfo.GetCultureInfo("en-US")) + " MiB"
        : "—";

    static string Savings(long source, long current)
    {
        if (source <= 0 || current <= 0 || current >= source) return "—";
        double percent = (1.0 - (double)current / source) * 100.0;
        return percent.ToString("N1", Localization.IsPortuguese
            ? CultureInfo.GetCultureInfo("pt-BR") : CultureInfo.GetCultureInfo("en-US")) + "%";
    }

    async Task SetCoverAsync(byte[] bytes, int request)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            using var raStream = stream.AsRandomAccessStream();
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(raStream);
            if (disposed || request != coverRenderRequest
                || !ReferenceEquals(coverRenderRequested, bytes) || !ReferenceEquals(cover, bytes)) return;
            renderedCover = bytes;
            coverRenderRequested = null;
            coverImage.Source = bitmap;
            coverImage.Visibility = Visibility.Visible;
            coverPlaceholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception)
        {
            if (disposed || request != coverRenderRequest
                || !ReferenceEquals(coverRenderRequested, bytes)) return;
            coverRenderRequested = null;
            coverImage.Visibility = Visibility.Collapsed;
            coverPlaceholder.Visibility = Visibility.Visible;
        }
    }

    public string FactsSummary() => string.Join(" | ",
        titleText.Text, statusText.Text,
        values["Serial"].Text, values["Platform"].Text, values["Region"].Text,
        values["Media type"].Text, values["Original format"].Text,
        values["Original size"].Text, values["CHD size"].Text, values["Savings"].Text);

    public double CoverHeight => coverHost.ActualHeight;
    internal string LookupTextForTest => lookupText.Text;
    internal bool CoverLoadedForTest => cover is { Length: > 0 };
    internal string CoverStatusText => Localization.T("Game cover");
    public (GameInfo Info, byte[] Cover, int Width, int Height, string Format) SnapshotForViewer()
    {
        int width = 0, height = 0;
        if (cover != null) CoverImageValidator.TryInspect(cover, out width, out height, out _);
        return (current, cover == null ? null : cover.ToArray(), width, height,
            CoverImageValidator.DetectFormat(cover));
    }
    internal void SetCoverForTest(byte[] bytes, GameInfo info)
    {
        if (disposed || bytes == null) return;
        if (!CoverImageValidator.TryInspect(bytes, out _, out _, out _)) return;
        current = info ?? current;
        cover = bytes;
        appliedCover = new CoverResult
        {
            Status = CoverStatus.Loaded, Bytes = bytes, Width = 0, Height = 0
        };
        Render();
    }
    internal void ActivateCoverForTest() => CoverActivated?.Invoke();
    internal bool RetryVisibleForTest => retryButton.Visibility == Visibility.Visible;
    internal bool TitleSearchVisibleForTest => titleSearchRow.Visibility == Visibility.Visible;
    internal string RetryLabelForTest => retryButton.Content as string ?? "";
    internal void ApplyLookupResultForTest(LookupResult result)
    {
        if (disposed || result == null) return;
        lookupSession.Cancel();
        querying = false;
        ApplyLookupResult(result, false);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lookupSession.Dispose();
        CancelCover();
        try { lifetime.Cancel(); } catch (Exception) { }
        lifetime.Dispose();
        NotifyWorkState();
    }
}
