using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Shortcuts;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>
/// Settings center. Covers the settings whose behaviour exists today (theme, tray, folders,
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
    private readonly HotkeyService _hotkeys;

    public SettingsViewModel(
        ISettingsService settings,
        IThemeService theme,
        IDialogService dialogs,
        IAppPaths paths,
        ISystemClock clock,
        AppInfo appInfo,
        HotkeyService hotkeys,
        ILogger<SettingsViewModel> logger)
    {
        _hotkeys = hotkeys;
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
    public partial bool StartWithWindows { get; set; }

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
    public partial bool CrashSafeFiles { get; set; }

    [ObservableProperty]
    public partial bool MinimizeWhileRecording { get; set; }

    [ObservableProperty]
    public partial bool CheckForUpdatesAutomatically { get; set; }

    [ObservableProperty]
    public partial UpdateChannel Channel { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutError))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string StartStopShortcut { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutError))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string PauseResumeShortcut { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutError))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string ScreenshotShortcut { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortcutError))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string DrawingShortcut { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HighlightCursor { get; set; }

    [ObservableProperty]
    public partial bool ShowClicks { get; set; }

    /// <summary>Shortcuts that another program owns, from the last registration.</summary>
    [ObservableProperty]
    public partial string? ShortcutConflicts { get; private set; }

    /// <summary>Problem with the shortcuts as typed, or null.</summary>
    public string? ShortcutError
    {
        get
        {
            string[] all = [StartStopShortcut, PauseResumeShortcut, ScreenshotShortcut, DrawingShortcut];
            if (all.Any(s => s.Length > 0 && !HotkeyGesture.TryParse(s, out _)))
            {
                return "Each shortcut needs at least one of Ctrl, Alt, Shift or Win plus a key (function keys and Print Screen work alone).";
            }

            var used = all.Select(s => HotkeyGesture.TryParse(s, out var g) ? g : null).OfType<HotkeyGesture>().ToList();
            return used.Count != used.Distinct().Count() ? "Two actions use the same shortcut." : null;
        }
    }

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
        StartWithWindows = s.General.StartWithWindows;
        RecordingsFolder = s.Storage.RecordingsFolder;
        ScreenshotsFolder = s.Storage.ScreenshotsFolder;
        CountdownSeconds = s.Recording.CountdownSeconds;
        QualityPreset = RecordingQualityPresets.Find(s.Recording.QualityPresetId) ?? RecordingQualityPresets.HighQuality;
        FileNamePattern = s.Recording.FileNamePattern;
        CrashSafeFiles = s.Recording.CrashSafeFiles;
        MinimizeWhileRecording = s.Recording.MinimizeWhileRecording;
        CheckForUpdatesAutomatically = s.Updates.CheckAutomatically;
        Channel = s.Updates.Channel;
        StartStopShortcut = s.Shortcuts.StartStopRecording;
        PauseResumeShortcut = s.Shortcuts.PauseResumeRecording;
        ScreenshotShortcut = s.Shortcuts.TakeScreenshot;
        DrawingShortcut = s.Shortcuts.ToggleDrawing;
        HighlightCursor = s.Overlays.HighlightCursor;
        ShowClicks = s.Overlays.ShowClicks;
        ShowConflicts();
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

    private bool CanSave() => RecordingFileNamer.IsValidPattern(FileNamePattern) && ShortcutError is null;

    [RelayCommand]
    private void ResetShortcuts()
    {
        var defaults = new ShortcutSettings();
        StartStopShortcut = defaults.StartStopRecording;
        PauseResumeShortcut = defaults.PauseResumeRecording;
        ScreenshotShortcut = defaults.TakeScreenshot;
        DrawingShortcut = defaults.ToggleDrawing;
    }

    private void ShowConflicts() => ShortcutConflicts = _hotkeys.Conflicts.Count == 0
        ? null
        : $"Another program already uses: {string.Join(", ", _hotkeys.Conflicts)}. Pick a different shortcut.";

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
                StartWithWindows = StartWithWindows,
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
                CrashSafeFiles = CrashSafeFiles,
                MinimizeWhileRecording = MinimizeWhileRecording,
            },
            Updates = current.Updates with
            {
                CheckAutomatically = CheckForUpdatesAutomatically,
                Channel = Channel,
            },
            Shortcuts = new ShortcutSettings
            {
                StartStopRecording = StartStopShortcut,
                PauseResumeRecording = PauseResumeShortcut,
                TakeScreenshot = ScreenshotShortcut,
                ToggleDrawing = DrawingShortcut,
            },
            Overlays = current.Overlays with { HighlightCursor = HighlightCursor, ShowClicks = ShowClicks },
        };

        try
        {
            await _settings.SaveAsync(updated);
            _theme.Apply(Theme);
            if (Environment.ProcessPath is { } exe)
            {
                DTechCaptureStudio.Platform.Windows.Interop.StartupRegistration.Set(StartWithWindows, exe);
            }

            ShowConflicts();
            IsStatusError = false;
            StatusMessage = "Settings saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            LogSaveFailed(ex);
            IsStatusError = true;
            StatusMessage = $"Settings could not be saved: {ex.Message}";
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Saving settings failed")]
    private partial void LogSaveFailed(Exception exception);
}
