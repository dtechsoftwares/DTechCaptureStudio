using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Capture;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Abstractions;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>What a screenshot covers.</summary>
public enum ScreenshotMode
{
    Screen,
    Window,
    Region,
}

/// <summary>Screenshots page: choose a target and options, capture, and see the result.</summary>
public sealed partial class ScreenshotsViewModel : PageViewModel
{
    private readonly ScreenshotService _screenshots;
    private readonly IMonitorService _monitors;
    private readonly IWindowEnumerationService _windows;
    private readonly IRegionSelector _regionSelector;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly IAppPaths _paths;
    private readonly ILogger<ScreenshotsViewModel> _logger;

    public ScreenshotsViewModel(
        ScreenshotService screenshots, IMonitorService monitors, IWindowEnumerationService windows, IRegionSelector regionSelector,
        ISettingsService settings, IDialogService dialogs, IAppPaths paths, ILogger<ScreenshotsViewModel> logger)
    {
        _screenshots = screenshots;
        _monitors = monitors;
        _windows = windows;
        _regionSelector = regionSelector;
        _settings = settings;
        _dialogs = dialogs;
        _paths = paths;
        _logger = logger;
    }

    /// <inheritdoc />
    public override string Title => "Screenshots";

    public IReadOnlyList<ScreenshotMode> Modes { get; } = Enum.GetValues<ScreenshotMode>();

    public IReadOnlyList<ScreenshotFormat> Formats { get; } = Enum.GetValues<ScreenshotFormat>();

    public IReadOnlyList<int> DelayChoices { get; } = [0, 1, 2, 3, 5, 10];

    public ObservableCollection<MonitorChoice> Monitors { get; } = [];

    public ObservableCollection<CaptureWindowInfo> Windows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScreenMode), nameof(IsWindowMode), nameof(IsRegionMode))]
    [NotifyCanExecuteChangedFor(nameof(CaptureCommand))]
    public partial ScreenshotMode Mode { get; set; }

    public bool IsScreenMode => Mode == ScreenshotMode.Screen;

    public bool IsWindowMode => Mode == ScreenshotMode.Window;

    public bool IsRegionMode => Mode == ScreenshotMode.Region;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CaptureCommand))]
    public partial MonitorChoice? SelectedMonitor { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CaptureCommand))]
    public partial CaptureWindowInfo? SelectedWindow { get; set; }

    [ObservableProperty]
    public partial ScreenshotFormat Format { get; set; }

    [ObservableProperty]
    public partial int JpegQuality { get; set; }

    [ObservableProperty]
    public partial int DelaySeconds { get; set; }

    [ObservableProperty]
    public partial bool CopyToClipboard { get; set; }

    [ObservableProperty]
    public partial bool IncludeCursor { get; set; }

    [ObservableProperty]
    public partial bool HideAppWhileCapturing { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CaptureCommand))]
    public partial bool IsCapturing { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Pick what to capture, then take a screenshot.";

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial BitmapImage? LastImage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowLastCommand))]
    public partial string? LastPath { get; set; }

    public override void OnNavigatedTo()
    {
        var s = _settings.Current.Screenshots;
        Format = s.Format;
        JpegQuality = s.JpegQuality;
        DelaySeconds = s.DelaySeconds;
        CopyToClipboard = s.CopyToClipboard;
        IncludeCursor = s.IncludeCursor;
        RefreshMonitors();
        RefreshWindows();
    }

    [RelayCommand]
    private void RefreshMonitors()
    {
        var previous = SelectedMonitor?.Monitor?.Id;
        Monitors.Clear();
        var monitors = _monitors.GetMonitors();
        if (monitors.Count > 1)
        {
            Monitors.Add(new MonitorChoice($"All monitors ({monitors.Count})", null));
        }

        foreach (var monitor in monitors)
        {
            Monitors.Add(new MonitorChoice(monitor.Description, monitor));
        }

        SelectedMonitor = Monitors.FirstOrDefault(m => m.Monitor?.Id == previous && previous is not null)
            ?? Monitors.FirstOrDefault(m => m.Monitor?.IsPrimary == true) ?? Monitors.FirstOrDefault();
    }

    [RelayCommand]
    private void RefreshWindows()
    {
        var previous = SelectedWindow?.Handle;
        Windows.Clear();
        foreach (var window in _windows.GetCapturableWindows())
        {
            Windows.Add(window);
        }

        SelectedWindow = Windows.FirstOrDefault(w => w.Handle == previous) ?? Windows.FirstOrDefault();
    }

    private bool CanCapture() => !IsCapturing && Mode switch
    {
        ScreenshotMode.Window => SelectedWindow is not null,
        _ => SelectedMonitor is not null,
    };

    [RelayCommand(CanExecute = nameof(CanCapture))]
    private async Task CaptureAsync()
    {
        IsCapturing = true;
        HasError = false;
        var window = Application.Current.MainWindow;
        bool hidden = false;
        try
        {
            await SaveOptionsAsync().ConfigureAwait(true);
            var target = await BuildTargetAsync().ConfigureAwait(true);
            if (target is null)
            {
                Status = "Screenshot cancelled.";
                return;
            }

            for (int i = DelaySeconds; i > 0; i--)
            {
                Status = $"Capturing in {i}…";
                await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
            }

            // Keep this window out of screen and region shots; window shots capture only their window.
            if (HideAppWhileCapturing && target is not WindowCaptureTarget && window is not null && window.IsVisible)
            {
                window.Hide();
                hidden = true;
                await Task.Delay(TimeSpan.FromMilliseconds(250)).ConfigureAwait(true);
            }

            var result = await _screenshots.CaptureAsync(target).ConfigureAwait(true);
            LastPath = result.FilePath;
            LastImage = LoadPreview(result.FilePath);
            Status = result.CopiedToClipboard
                ? $"Saved {Path.GetFileName(result.FilePath)} ({result.Width} × {result.Height}) and copied it to the clipboard."
                : $"Saved {Path.GetFileName(result.FilePath)} ({result.Width} × {result.Height}).";
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or IOException or UnauthorizedAccessException
                                   or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException
                                   or SharpGen.Runtime.SharpGenException)
        {
            LogFailed(ex);
            HasError = true;
            Status = $"The screenshot failed: {ex.Message}";
        }
        finally
        {
            if (hidden)
            {
                window!.Show();
                window.Activate();
            }

            IsCapturing = false;
        }
    }

    private bool CanShowLast() => LastPath is not null && File.Exists(LastPath);

    [RelayCommand(CanExecute = nameof(CanShowLast))]
    private void ShowLast() => _dialogs.ShowInFolder(LastPath!);

    [RelayCommand]
    private void OpenFolder()
    {
        string folder = _settings.Current.Storage.ScreenshotsFolder ?? _paths.DefaultScreenshotsFolder;
        Directory.CreateDirectory(folder);
        _dialogs.OpenFolder(folder);
    }

    private async Task<CaptureTarget?> BuildTargetAsync()
    {
        switch (Mode)
        {
            case ScreenshotMode.Window:
                return SelectedWindow is { } w ? new WindowCaptureTarget(w) : null;
            case ScreenshotMode.Region:
                var monitor = SelectedMonitor?.Monitor ?? _monitors.GetMonitors().FirstOrDefault(m => m.IsPrimary);
                if (monitor is null)
                {
                    return null;
                }

                // Let the selector window close fully before the capture starts.
                var region = _regionSelector.SelectRegion(monitor, null);
                await Task.Delay(TimeSpan.FromMilliseconds(150)).ConfigureAwait(true);
                return region is { } r ? new RegionCaptureTarget(monitor, r) : null;
            default:
                return SelectedMonitor switch
                {
                    { Monitor: { } m } => new MonitorCaptureTarget(m),
                    { Monitor: null } => new DesktopCaptureTarget(_monitors.GetMonitors()),
                    _ => null,
                };
        }
    }

    private async Task SaveOptionsAsync()
    {
        var current = _settings.Current;
        var options = current.Screenshots with
        {
            Format = Format,
            JpegQuality = Math.Clamp(JpegQuality, 50, 100),
            DelaySeconds = DelaySeconds,
            CopyToClipboard = CopyToClipboard,
            IncludeCursor = IncludeCursor,
        };
        if (options != current.Screenshots)
        {
            await _settings.SaveAsync(current with { Screenshots = options }).ConfigureAwait(true);
        }
    }

    private static BitmapImage LoadPreview(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 960;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Screenshot failed")]
    private partial void LogFailed(Exception exception);
}
