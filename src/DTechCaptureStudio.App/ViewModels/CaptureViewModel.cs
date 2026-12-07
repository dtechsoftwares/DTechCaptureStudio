using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Capture;
using DTechCaptureStudio.Capture.Gpu;
using DTechCaptureStudio.Capture.Sources;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>Which kind of target a capture page records.</summary>
public enum CaptureMode
{
    Screen,
    Window,
    Region,
}

/// <summary>A monitor entry in a picker; a null monitor means every monitor combined.</summary>
public sealed record MonitorChoice(string Label, DisplayMonitor? Monitor)
{
    public override string ToString() => Label;
}

/// <summary>A capture back end entry in a picker.</summary>
public sealed record BackendChoice(string Label, CaptureBackend Backend)
{
    public override string ToString() => Label;
}

/// <summary>
/// Record Screen, Record Window and Record Region pages: choose the target and capture options, and run a
/// live capture test that shows a preview with measured frame rate and drops. Saving to a file comes with encoding.
/// </summary>
public sealed partial class CaptureViewModel : PageViewModel, IDisposable
{
    private static readonly TimeSpan PreviewInterval = TimeSpan.FromMilliseconds(200);

    private readonly IMonitorService _monitors;
    private readonly IWindowEnumerationService _windows;
    private readonly ICaptureSourceFactory _factory;
    private readonly GraphicsDevice _graphics;
    private readonly IRegionSelector _regionSelector;
    private readonly ILogger<CaptureViewModel> _logger;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _statsTimer;

    private ICaptureSource? _source;
    private Task? _pump;

    public CaptureViewModel(
        CaptureMode mode, IMonitorService monitors, IWindowEnumerationService windows, ICaptureSourceFactory factory,
        GraphicsDevice graphics, IRegionSelector regionSelector, ILogger<CaptureViewModel> logger)
    {
        Mode = mode;
        _monitors = monitors;
        _windows = windows;
        _factory = factory;
        _graphics = graphics;
        _regionSelector = regionSelector;
        _logger = logger;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _statsTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => UpdateStats(), _dispatcher);
        _statsTimer.Stop();

        Backends =
        [
            new("Automatic (recommended)", CaptureBackend.Automatic),
            new("Windows Graphics Capture", CaptureBackend.WindowsGraphicsCapture),
        ];
        if (mode != CaptureMode.Window)
        {
            Backends.Add(new("DXGI Desktop Duplication (compatibility)", CaptureBackend.DesktopDuplication));
        }

        SelectedBackend = Backends[0];
    }

    public CaptureMode Mode { get; }

    public override string Title => Mode switch
    {
        CaptureMode.Screen => "Record Screen",
        CaptureMode.Window => "Record Window",
        _ => "Record Region",
    };

    public string Subtitle => Mode switch
    {
        CaptureMode.Screen => "Capture one monitor, or every monitor combined into one desktop.",
        CaptureMode.Window => "Capture one application window, even while other windows cover it.",
        _ => "Draw an area on a monitor and capture only that area.",
    };

    public bool IsScreenMode => Mode == CaptureMode.Screen;

    public bool IsWindowMode => Mode == CaptureMode.Window;

    public bool IsRegionMode => Mode == CaptureMode.Region;

    public bool UsesMonitor => Mode != CaptureMode.Window;

    public ObservableCollection<MonitorChoice> Monitors { get; } = [];

    public ObservableCollection<CaptureWindowInfo> Windows { get; } = [];

    public ObservableCollection<BackendChoice> Backends { get; }

    public bool IsBorderToggleSupported { get; } = WindowsGraphicsCaptureSource.IsBorderToggleSupported;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand))]
    public partial MonitorChoice? SelectedMonitor { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand))]
    public partial CaptureWindowInfo? SelectedWindow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegionDescription))]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand))]
    public partial ScreenRect? SelectedRegion { get; set; }

    [ObservableProperty]
    public partial BackendChoice? SelectedBackend { get; set; }

    [ObservableProperty]
    public partial bool CaptureCursor { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowCaptureBorder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand), nameof(StopTestCommand))]
    public partial bool IsTesting { get; set; }

    [ObservableProperty]
    public partial WriteableBitmap? Preview { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Choose what to capture, then run a capture test.";

    [ObservableProperty]
    public partial string Statistics { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    public string RegionDescription => SelectedRegion is { } r
        ? $"{r.Width} × {r.Height} at ({r.X}, {r.Y}) on {SelectedMonitor?.Label}"
        : "No region selected yet.";

    public override void OnNavigatedTo()
    {
        RefreshMonitors();
        if (IsWindowMode)
        {
            RefreshWindows();
        }
    }

    public override void OnNavigatedFrom() => _ = StopTestAsync();

    partial void OnSelectedMonitorChanged(MonitorChoice? oldValue, MonitorChoice? newValue)
    {
        if (IsRegionMode && oldValue?.Monitor?.Id != newValue?.Monitor?.Id)
        {
            SelectedRegion = null;
        }
    }

    [RelayCommand]
    private void RefreshMonitors()
    {
        var previous = SelectedMonitor?.Monitor?.Id;
        bool wasAll = SelectedMonitor is { Monitor: null };
        Monitors.Clear();
        try
        {
            var monitors = _monitors.GetMonitors();
            if (IsScreenMode && monitors.Count > 1)
            {
                Monitors.Add(new MonitorChoice($"All monitors ({monitors.Count})", null));
            }

            foreach (var monitor in monitors)
            {
                Monitors.Add(new MonitorChoice(monitor.Description, monitor));
            }
        }
        catch (InvalidOperationException ex)
        {
            ShowError("Could not list monitors.", ex);
        }

        SelectedMonitor = Monitors.FirstOrDefault(m => wasAll ? m.Monitor is null : m.Monitor?.Id == previous)
            ?? Monitors.FirstOrDefault(m => m.Monitor?.IsPrimary == true)
            ?? Monitors.FirstOrDefault();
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

    [RelayCommand]
    private void SelectRegion()
    {
        if (SelectedMonitor?.Monitor is not { } monitor)
        {
            return;
        }

        var region = _regionSelector.SelectRegion(monitor, SelectedRegion);
        if (region is not null)
        {
            SelectedRegion = region;
        }
    }

    [RelayCommand]
    private void UseRegionPreset(string preset)
    {
        if (SelectedMonitor?.Monitor is not { } monitor)
        {
            return;
        }

        var size = preset switch
        {
            "720p" => Resolution.Hd720,
            "1080p" => Resolution.FullHd1080,
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown region preset."),
        };
        SelectedRegion = RegionMath.CenterPreset(size, monitor.Bounds);
    }

    private bool CanStartTest() => !IsTesting && BuildTarget() is not null;

    [RelayCommand(CanExecute = nameof(CanStartTest))]
    private async Task StartTestAsync()
    {
        var target = BuildTarget();
        if (target is null)
        {
            return;
        }

        HasError = false;
        IsTesting = true;
        Preview = null;
        Status = "Starting capture…";
        var options = new CaptureOptions(SelectedBackend?.Backend ?? CaptureBackend.Automatic, CaptureCursor, ShowCaptureBorder);

        try
        {
            var source = _factory.Create(target, options);
            source.Ended += OnSourceEnded;
            _source = source;
            await source.StartAsync().ConfigureAwait(true);
            Status = $"Capturing {source.FrameSize} with {DescribeBackend(source.Backend)} on {_graphics.AdapterName}. Nothing is being saved.";
            _pump = Task.Run(() => PumpAsync(source));
            _statsTimer.Start();
            LogTestStarted(target.ModeName, source.Backend);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException
                                   or System.Runtime.InteropServices.COMException or SharpGen.Runtime.SharpGenException)
        {
            ShowError("Capture could not start.", ex);
            await StopTestAsync().ConfigureAwait(true);
        }
    }

    private bool CanStopTest() => IsTesting;

    [RelayCommand(CanExecute = nameof(CanStopTest))]
    private async Task StopTestAsync()
    {
        var source = _source;
        _source = null;
        _statsTimer.Stop();
        if (source is not null)
        {
            source.Ended -= OnSourceEnded;
            UpdateStats(source);
            await source.StopAsync().ConfigureAwait(true);
            if (_pump is not null)
            {
                await _pump.ConfigureAwait(true);
            }

            await source.DisposeAsync().ConfigureAwait(true);
            if (!HasError)
            {
                Status = "Capture test stopped.";
            }
        }

        _pump = null;
        IsTesting = false;
    }

    public void Dispose()
    {
        _statsTimer.Stop();
        _ = StopTestAsync();
    }

    private CaptureTarget? BuildTarget()
    {
        switch (Mode)
        {
            case CaptureMode.Window:
                return SelectedWindow is { } w ? new WindowCaptureTarget(w) : null;
            case CaptureMode.Region:
                return SelectedMonitor?.Monitor is { } m && SelectedRegion is { } r ? new RegionCaptureTarget(m, r) : null;
            default:
                if (SelectedMonitor is null)
                {
                    return null;
                }

                return SelectedMonitor.Monitor is { } monitor
                    ? new MonitorCaptureTarget(monitor)
                    : new DesktopCaptureTarget(Monitors.Where(c => c.Monitor is not null).Select(c => c.Monitor!).ToList());
        }
    }

    private async Task PumpAsync(ICaptureSource source)
    {
        try
        {
            await PreviewFramesAsync(source).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The source completes its queue with the error that ended capture; Ended already reported it to the user.
            LogPumpEnded(ex);
        }
    }

    private async Task PreviewFramesAsync(ICaptureSource source)
    {
        using var readback = new FrameReadback(_graphics);
        var sinceLastPreview = Stopwatch.StartNew();
        bool first = true;
        await foreach (var frame in source.Frames.ReadAllAsync().ConfigureAwait(false))
        {
            using (frame)
            {
                if (!first && sinceLastPreview.Elapsed < PreviewInterval)
                {
                    continue;
                }

                first = false;
                sinceLastPreview.Restart();
                CpuFrame pixels;
                try
                {
                    pixels = readback.Read(frame);
                }
                catch (SharpGen.Runtime.SharpGenException ex)
                {
                    LogPreviewFailed(ex);
                    continue;
                }

                await _dispatcher.InvokeAsync(() => ShowPreview(pixels));
            }
        }
    }

    private void ShowPreview(CpuFrame pixels)
    {
        if (Preview is null || Preview.PixelWidth != pixels.Width || Preview.PixelHeight != pixels.Height)
        {
            Preview = new WriteableBitmap(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgr32, null);
        }

        Preview.WritePixels(new Int32Rect(0, 0, pixels.Width, pixels.Height), pixels.Pixels, pixels.Stride, 0);
    }

    private void OnSourceEnded(object? sender, CaptureEndedEventArgs e)
    {
        _dispatcher.InvokeAsync(async () =>
        {
            if (e.Reason == CaptureEndReason.TargetClosed)
            {
                Status = "The window or display being captured closed, so capture stopped.";
            }
            else if (e.Error is not null)
            {
                ShowError(e.Reason == CaptureEndReason.DeviceLost
                    ? "The graphics driver reset during capture. Start the test again."
                    : "Capture stopped because of an error.", e.Error);
            }

            await StopTestAsync().ConfigureAwait(true);
        });
    }

    private void UpdateStats() => UpdateStats(_source);

    private void UpdateStats(ICaptureSource? source)
    {
        if (source is null)
        {
            return;
        }

        var s = source.GetStatistics();
        Statistics = string.Create(System.Globalization.CultureInfo.CurrentCulture,
            $"{s.AverageFramesPerSecond:0.0} fps average · {s.FramesCaptured:N0} frames · {s.FramesDropped:N0} dropped · {s.Elapsed:mm\\:ss}");
    }

    private void ShowError(string message, Exception ex)
    {
        HasError = true;
        Status = $"{message} {ex.Message}";
        LogCaptureError(message, ex);
    }

    private static string DescribeBackend(CaptureBackend backend) => backend switch
    {
        CaptureBackend.DesktopDuplication => "DXGI Desktop Duplication",
        _ => "Windows Graphics Capture",
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Capture test started: {Mode} via {Backend}")]
    private partial void LogTestStarted(string mode, CaptureBackend backend);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Preview frame loop ended with the capture error")]
    private partial void LogPumpEnded(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Preview readback failed")]
    private partial void LogPreviewFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private partial void LogCaptureError(string message, Exception exception);
}
