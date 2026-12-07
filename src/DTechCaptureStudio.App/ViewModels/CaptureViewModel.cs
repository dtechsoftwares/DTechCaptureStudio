using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Capture;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Recording;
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

    private readonly IRecordingService _recorder;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly IAudioDeviceService _audioDevices;
    private readonly DispatcherTimer _recordingTimer;
    private CancellationTokenSource? _countdown;
    private ICaptureSource? _source;
    private Task? _pump;
    private bool _encodersChecked;

    public CaptureViewModel(
        CaptureMode mode, IMonitorService monitors, IWindowEnumerationService windows, ICaptureSourceFactory factory,
        GraphicsDevice graphics, IRegionSelector regionSelector, IRecordingService recorder, ISettingsService settings,
        IDialogService dialogs, IAudioDeviceService audioDevices, ILogger<CaptureViewModel> logger)
    {
        Mode = mode;
        _monitors = monitors;
        _windows = windows;
        _factory = factory;
        _graphics = graphics;
        _regionSelector = regionSelector;
        _logger = logger;
        _recorder = recorder;
        _settings = settings;
        _dialogs = dialogs;
        _audioDevices = audioDevices;
        var audio = settings.Current.Audio;
        RecordSystemAudio = audio.RecordSystemAudio;
        RecordMicrophone = audio.RecordMicrophone;
        SystemVolumePercent = audio.SystemVolume * 100;
        MicrophoneVolumePercent = audio.MicrophoneVolume * 100;
        _recorder.Completed += OnRecordingCompleted;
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

        QualityPresets = RecordingQualityPresets.All.Where(p => p.RateControl != RateControlMode.Lossless).ToList();
        SelectedQuality = RecordingQualityPresets.Find(settings.Current.Recording.QualityPresetId) is { RateControl: not RateControlMode.Lossless } q
            ? q
            : RecordingQualityPresets.HighQuality;
        SelectedResolution = ResolutionPreset.Native;
        SelectedFramesPerSecond = 30;
        _recordingTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => UpdateRecordingProgress(), _dispatcher);
        _recordingTimer.Stop();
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
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand), nameof(RecordCommand))]
    public partial MonitorChoice? SelectedMonitor { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand), nameof(RecordCommand))]
    public partial CaptureWindowInfo? SelectedWindow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegionDescription))]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand), nameof(RecordCommand))]
    public partial ScreenRect? SelectedRegion { get; set; }

    [ObservableProperty]
    public partial BackendChoice? SelectedBackend { get; set; }

    [ObservableProperty]
    public partial bool CaptureCursor { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowCaptureBorder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartTestCommand), nameof(StopTestCommand), nameof(RecordCommand))]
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
        if (_encodersChecked is false)
        {
            _encodersChecked = true;
            DetectEncoders();
        }

        RefreshMonitors();
        RefreshAudioDevices();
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

    private bool CanStartTest() => !IsTesting && !IsBusyRecording && BuildTarget() is not null;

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



    // ---- Audio -----------------------------------------------------------------------------------------------

    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = [];

    public ObservableCollection<AudioDeviceInfo> InputDevices { get; } = [];

    public ObservableCollection<AudioLevelViewModel> AudioLevels { get; } = [];

    [ObservableProperty]
    public partial bool RecordSystemAudio { get; set; }

    [ObservableProperty]
    public partial bool RecordMicrophone { get; set; }

    [ObservableProperty]
    public partial AudioDeviceInfo? SelectedOutputDevice { get; set; }

    [ObservableProperty]
    public partial AudioDeviceInfo? SelectedInputDevice { get; set; }

    [ObservableProperty]
    public partial double SystemVolumePercent { get; set; }

    [ObservableProperty]
    public partial double MicrophoneVolumePercent { get; set; }

    [ObservableProperty]
    public partial string AudioStatus { get; set; } = string.Empty;

    [RelayCommand]
    private void RefreshAudioDevices()
    {
        var audio = _settings.Current.Audio;
        try
        {
            Fill(OutputDevices, _audioDevices.GetDevices(AudioDeviceKind.Output));
            Fill(InputDevices, _audioDevices.GetDevices(AudioDeviceKind.Input));
            AudioStatus = InputDevices.Count == 0 ? "No microphone found." : string.Empty;
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            AudioStatus = $"Could not list audio devices: {ex.Message}";
            LogAudioDevicesFailed(ex);
        }

        SelectedOutputDevice = OutputDevices.FirstOrDefault(d => d.Id == (SelectedOutputDevice?.Id ?? audio.SystemDeviceId))
            ?? OutputDevices.FirstOrDefault();
        SelectedInputDevice = InputDevices.FirstOrDefault(d => d.Id == (SelectedInputDevice?.Id ?? audio.MicrophoneDeviceId))
            ?? InputDevices.FirstOrDefault();

        static void Fill(ObservableCollection<AudioDeviceInfo> target, IReadOnlyList<AudioDeviceInfo> devices)
        {
            target.Clear();
            foreach (var device in devices)
            {
                target.Add(device);
            }
        }
    }

    private AudioRequest BuildAudioRequest()
    {
        var sources = new List<AudioSourceRequest>();
        if (RecordSystemAudio)
        {
            sources.Add(new AudioSourceRequest(AudioDeviceKind.Output, SelectedOutputDevice?.IsDefault == true ? null : SelectedOutputDevice?.Id, SystemVolumePercent / 100));
        }

        if (RecordMicrophone)
        {
            sources.Add(new AudioSourceRequest(AudioDeviceKind.Input, SelectedInputDevice?.IsDefault == true ? null : SelectedInputDevice?.Id, MicrophoneVolumePercent / 100));
        }

        return new AudioRequest(sources, _settings.Current.Audio.BitrateKbps);
    }

    private async Task SaveAudioChoicesAsync()
    {
        var current = _settings.Current;
        var audio = current.Audio with
        {
            RecordSystemAudio = RecordSystemAudio,
            RecordMicrophone = RecordMicrophone,
            SystemDeviceId = SelectedOutputDevice is { IsDefault: false } o ? o.Id : null,
            MicrophoneDeviceId = SelectedInputDevice is { IsDefault: false } i ? i.Id : null,
            SystemVolume = SystemVolumePercent / 100,
            MicrophoneVolume = MicrophoneVolumePercent / 100,
        };
        if (audio != current.Audio)
        {
            try
            {
                await _settings.SaveAsync(current with { Audio = audio }).ConfigureAwait(true);
            }
            catch (IOException ex)
            {
                // Recording still starts; only the remembered defaults are not updated.
                LogAudioSaveFailed(ex);
            }
        }
    }

    private void UpdateAudioLevels(RecordingSession session)
    {
        var levels = session.GetAudioLevels();
        if (AudioLevels.Count != levels.Count)
        {
            AudioLevels.Clear();
            for (int i = 0; i < levels.Count; i++)
            {
                int index = i;
                AudioLevels.Add(new AudioLevelViewModel(levels[i].Name, levels[i].Kind, muted => _recorder.Current?.SetAudioMuted(index, muted)));
            }
        }

        for (int i = 0; i < levels.Count; i++)
        {
            AudioLevels[i].Update(levels[i]);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listing audio devices failed")]
    private partial void LogAudioDevicesFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving audio choices failed")]
    private partial void LogAudioSaveFailed(Exception exception);

    // ---- Recording -------------------------------------------------------------------------------------------

    public IReadOnlyList<ResolutionPreset> Resolutions { get; } = ResolutionPreset.BuiltIn;

    public IReadOnlyList<int> FrameRateChoices { get; } = FrameRates.Standard;

    public IReadOnlyList<RecordingQualityPreset> QualityPresets { get; }

    public ObservableCollection<VideoCodec> Codecs { get; } = [VideoCodec.H264];

    [ObservableProperty]
    public partial ResolutionPreset SelectedResolution { get; set; }

    [ObservableProperty]
    public partial int SelectedFramesPerSecond { get; set; }

    [ObservableProperty]
    public partial RecordingQualityPreset SelectedQuality { get; set; }

    [ObservableProperty]
    public partial VideoCodec SelectedCodec { get; set; }

    [ObservableProperty]
    public partial string EncoderDescription { get; set; } = "Checking video encoders…";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecordCommand), nameof(StopRecordingCommand), nameof(StartTestCommand), nameof(CancelCountdownCommand))]
    [NotifyPropertyChangedFor(nameof(IsBusyRecording))]
    public partial bool IsCountingDown { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecordCommand), nameof(StopRecordingCommand), nameof(PauseRecordingCommand), nameof(ResumeRecordingCommand), nameof(StartTestCommand))]
    [NotifyPropertyChangedFor(nameof(IsBusyRecording))]
    public partial bool IsRecording { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseRecordingCommand), nameof(ResumeRecordingCommand))]
    public partial bool IsPaused { get; set; }

    [ObservableProperty]
    public partial string RecordingTime { get; set; } = "00:00:00";

    [ObservableProperty]
    public partial string RecordingDetails { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowLastRecordingCommand))]
    public partial string? LastRecordingPath { get; set; }

    public bool IsBusyRecording => IsRecording || IsCountingDown;

    private bool CanRecord() => !IsTesting && !IsBusyRecording && _recorder.Current is null && BuildTarget() is not null;

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private async Task RecordAsync()
    {
        var target = BuildTarget();
        if (target is null)
        {
            return;
        }

        HasError = false;
        int seconds = _settings.Current.Recording.CountdownSeconds;
        if (seconds > 0)
        {
            _countdown = new CancellationTokenSource();
            IsCountingDown = true;
            var token = _countdown.Token;
            var overlay = new DTechCaptureStudio.App.Overlays.CountdownOverlayWindow(() => _countdown?.Cancel());
            try
            {
                overlay.Show();
                for (int i = seconds; i > 0; i--)
                {
                    Status = $"Recording starts in {i}…";
                    overlay.ShowNumber(i);
                    await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(true);
                }
            }
            catch (OperationCanceledException)
            {
                Status = "Recording cancelled.";
                return;
            }
            finally
            {
                overlay.Close();
                IsCountingDown = false;
                _countdown?.Dispose();
                _countdown = null;
            }
        }

        var request = new RecordingRequest(
            target,
            new CaptureOptions(SelectedBackend?.Backend ?? CaptureBackend.Automatic, CaptureCursor, ShowCaptureBorder),
            SelectedResolution, SelectedFramesPerSecond, SelectedQuality, SelectedCodec, BuildAudioRequest());
        try
        {
            await SaveAudioChoicesAsync().ConfigureAwait(true);
            Status = "Starting recording…";
            var session = await _recorder.StartAsync(request).ConfigureAwait(true);
            IsRecording = true;
            IsPaused = false;
            Status = $"Recording to {Path.GetFileName(session.FilePath)}";
            _recordingTimer.Start();
            AudioLevels.Clear();
            UpdateRecordingProgress();
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or IOException
                                   or UnauthorizedAccessException or System.Runtime.InteropServices.COMException
                                   or SharpGen.Runtime.SharpGenException or System.ComponentModel.Win32Exception)
        {
            ShowError("Recording could not start.", ex);
        }
    }

    private bool CanCancelCountdown() => IsCountingDown;

    [RelayCommand(CanExecute = nameof(CanCancelCountdown))]
    private void CancelCountdown() => _countdown?.Cancel();

    private bool CanStopRecording() => IsRecording;

    [RelayCommand(CanExecute = nameof(CanStopRecording))]
    private async Task StopRecordingAsync()
    {
        if (_recorder.Current is { } session)
        {
            Status = "Finishing the video file…";
            await session.StopAsync().ConfigureAwait(true);
        }
    }

    private bool CanPause() => IsRecording && !IsPaused;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void PauseRecording()
    {
        _recorder.Current?.Pause();
        IsPaused = true;
        Status = "Paused. Nothing is recorded until you resume.";
    }

    private bool CanResume() => IsRecording && IsPaused;

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void ResumeRecording()
    {
        _recorder.Current?.Resume();
        IsPaused = false;
        Status = "Recording resumed.";
    }

    private bool CanShowLastRecording() => LastRecordingPath is not null && File.Exists(LastRecordingPath);

    [RelayCommand(CanExecute = nameof(CanShowLastRecording))]
    private void ShowLastRecording() => _dialogs.ShowInFolder(LastRecordingPath!);

    private void UpdateRecordingProgress()
    {
        if (_recorder.Current is not { } session)
        {
            return;
        }

        var p = session.GetProgress();
        // A global shortcut or the floating toolbar can pause or resume without going through this page.
        IsPaused = session.State == RecordingState.Paused;
        UpdateAudioLevels(session);
        RecordingTime = p.Duration.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        var settings = session.Settings;
        RecordingDetails = string.Create(System.Globalization.CultureInfo.CurrentCulture,
            $"{settings?.OutputSize} · {settings?.FramesPerSecond} fps · {settings?.Codec} · {p.FileSizeBytes / (1024.0 * 1024.0):0.0} MB · {p.FramesMissed:N0} late frames");
    }

    private void OnRecordingCompleted(object? sender, RecordingResult result) => _dispatcher.InvokeAsync(() =>
    {
        _recordingTimer.Stop();
        IsRecording = false;
        IsPaused = false;
        LastRecordingPath = result.Entry.FilePath;
        AudioLevels.Clear();
        string size = (result.Entry.SizeBytes / (1024.0 * 1024.0)).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
        string summary = $"{result.Entry.Duration:hh\\:mm\\:ss}, {size} MB";
        switch (result.Reason)
        {
            case RecordingStopReason.UserStopped:
                HasError = false;
                Status = $"Saved {Path.GetFileName(result.Entry.FilePath)} ({summary}).";
                break;
            case RecordingStopReason.TargetClosed:
                HasError = false;
                Status = $"The captured window or display closed. Saved what was recorded ({summary}).";
                break;
            case RecordingStopReason.LowDiskSpace:
                HasError = true;
                Status = $"Stopped because the drive is almost full. Saved what was recorded ({summary}).";
                break;
            default:
                ShowError($"Recording stopped because of an error after {summary}.", result.Error ?? new InvalidOperationException("Unknown error."));
                break;
        }
    });

    private void DetectEncoders()
    {
        try
        {
            var h264 = EncoderCatalog.Find(VideoCodec.H264);
            var hevc = EncoderCatalog.Find(VideoCodec.Hevc);
            if (hevc.Any(e => e.IsHardware) && !Codecs.Contains(VideoCodec.Hevc))
            {
                Codecs.Add(VideoCodec.Hevc);
            }

            var best = h264.FirstOrDefault(e => e.IsHardware);
            EncoderDescription = best is not null
                ? $"Hardware encoder: {best.Name}" + (hevc.Any(e => e.IsHardware) ? ". HEVC available." : ".")
                : "No hardware encoder found; Windows' software encoder will be used, which uses more CPU.";
        }
        catch (SharpGen.Runtime.SharpGenException ex)
        {
            EncoderDescription = "Could not check video encoders; recording will try the default encoder.";
            LogEncoderCheckFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Encoder detection failed")]
    private partial void LogEncoderCheckFailed(Exception exception);

    public void Dispose()
    {
        _recorder.Completed -= OnRecordingCompleted;
        _recordingTimer.Stop();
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
