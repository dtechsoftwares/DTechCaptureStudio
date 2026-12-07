using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>
/// Settings center. Phase 1 covers the settings whose behaviour exists today (theme, tray, folders,
/// file naming, defaults stored for later phases). Each change is validated before it is saved.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly IDialogService _dialogs;
    private readonly IAppPaths _paths;
    private readonly ISystemClock _clock;
    private readonly ILogger<SettingsViewModel> _logger;

    public SettingsViewModel(
        ISettingsService settings,
        IThemeService theme,
        IDialogService dialogs,
        IAppPaths paths,
        ISystemClock clock,
        AppInfo appInfo,
        ILogger<SettingsViewModel> logger)
    {
        _settings = settings;
        _theme = theme;
        _dialogs = dialogs;
        _paths = paths;
        _clock = clock;
        _logger = logger;
        AppInfo = appInfo;
    }

    /// <inheritdoc />
    public override string Title => "Settings";

    public AppInfo AppInfo { get; }

    public IReadOnlyList<AppTheme> Themes { get; } = Enum.GetValues<AppTheme>();

    public IReadOnlyList<UpdateChannel> Channels { get; } = Enum.GetValues<UpdateChannel>();

    public IReadOnlyList<RecordingQualityPreset> QualityPresets { get; } = RecordingQualityPresets.All;

    public IReadOnlyList<int> CountdownChoices { get; } = [0, 3, 5, 10];

    public string DefaultRecordingsFolder => _paths.DefaultRecordingsFolder;

    public string DefaultScreenshotsFolder => _paths.DefaultScreenshotsFolder;

    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    [ObservableProperty]
    public partial bool MinimizeToTray { get; set; }

    [ObservableProperty]
    public partial bool StartMinimized { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordingsFolderDisplay))]
    public partial string? RecordingsFolder { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScreenshotsFolderDisplay))]
    public partial string? ScreenshotsFolder { get; set; }

    [ObservableProperty]
    public partial int CountdownSeconds { get; set; }

    [ObservableProperty]
    public partial RecordingQualityPreset? QualityPreset { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileNamePreview), nameof(FileNamePatternError))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string FileNamePattern { get; set; } = RecordingFileNamer.DefaultPattern;

    [ObservableProperty]
    public partial bool CheckForUpdatesAutomatically { get; set; }

    [ObservableProperty]
    public partial UpdateChannel Channel { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsStatusError { get; private set; }

    public string RecordingsFolderDisplay => RecordingsFolder ?? $"{_paths.DefaultRecordingsFolder} (default)";

    public string ScreenshotsFolderDisplay => ScreenshotsFolder ?? $"{_paths.DefaultScreenshotsFolder} (default)";

    /// <summary>Example of the next recording's file name with the current pattern.</summary>
    public string FileNamePreview => RecordingFileNamer.IsValidPattern(FileNamePattern)
        ? RecordingFileNamer.BuildBaseName(FileNamePattern, new FileNameContext(_clock.Now, "Screen", Resolution.FullHd1080, 60)) + ".mp4"
        : string.Empty;

    public string? FileNamePatternError => RecordingFileNamer.IsValidPattern(FileNamePattern)
        ? null
        : "The pattern must include {date} or {time} and may only use {date}, {time}, {mode}, {width}, {height} and {fps}.";

    /// <summary>Loads the saved values each time the page is shown, discarding unsaved edits.</summary>
    public override void OnNavigatedTo()
    {
        var s = _settings.Current;
        Theme = s.General.Theme;
        MinimizeToTray = s.General.MinimizeToTray;
        StartMinimized = s.General.StartMinimized;
        RecordingsFolder = s.Storage.RecordingsFolder;
        ScreenshotsFolder = s.Storage.ScreenshotsFolder;
        CountdownSeconds = s.Recording.CountdownSeconds;
        QualityPreset = RecordingQualityPresets.Find(s.Recording.QualityPresetId) ?? RecordingQualityPresets.HighQuality;
        FileNamePattern = s.Recording.FileNamePattern;
        CheckForUpdatesAutomatically = s.Updates.CheckAutomatically;
        Channel = s.Updates.Channel;
        StatusMessage = null;
    }

    [RelayCommand]
    private void BrowseRecordingsFolder()
    {
        string? folder = _dialogs.PickFolder("Choose where recordings are saved", RecordingsFolder ?? _paths.DefaultRecordingsFolder);
        if (folder is not null)
        {
            RecordingsFolder = folder;
        }
    }

    [RelayCommand]
    private void ResetRecordingsFolder() => RecordingsFolder = null;

    [RelayCommand]
    private void BrowseScreenshotsFolder()
    {
        string? folder = _dialogs.PickFolder("Choose where screenshots are saved", ScreenshotsFolder ?? _paths.DefaultScreenshotsFolder);
        if (folder is not null)
        {
            ScreenshotsFolder = folder;
        }
    }

    [RelayCommand]
    private void ResetScreenshotsFolder() => ScreenshotsFolder = null;

    private bool CanSave() => RecordingFileNamer.IsValidPattern(FileNamePattern);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var current = _settings.Current;
        var updated = current with
        {
            General = current.General with
            {
                Theme = Theme,
                MinimizeToTray = MinimizeToTray,
                StartMinimized = StartMinimized,
            },
            Storage = current.Storage with
            {
                RecordingsFolder = RecordingsFolder,
                ScreenshotsFolder = ScreenshotsFolder,
            },
            Recording = current.Recording with
            {
                CountdownSeconds = CountdownSeconds,
                QualityPresetId = QualityPreset?.Id ?? RecordingQualityPresets.HighQuality.Id,
                FileNamePattern = FileNamePattern,
            },
            Updates = current.Updates with
            {
                CheckAutomatically = CheckForUpdatesAutomatically,
                Channel = Channel,
            },
        };

        try
        {
            await _settings.SaveAsync(updated);
            _theme.Apply(Theme);
            IsStatusError = false;
            StatusMessage = "Settings saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex);
            IsStatusError = true;
            StatusMessage = $"Settings could not be saved: {ex.Message}";
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Saving settings failed")]
    private partial void LogSaveFailed(Exception exception);
}
