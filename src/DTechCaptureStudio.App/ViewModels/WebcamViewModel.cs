using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Capture.Webcam;
using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Recording;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>
/// Webcam page: pick a camera, show it as a floating bubble that screen recordings include, change its
/// shape and size, or record the camera bubble on its own.
/// </summary>
public sealed partial class WebcamViewModel : PageViewModel, IDisposable
{
    private readonly WebcamService _webcam;
    private readonly IRecordingService _recorder;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly ILogger<WebcamViewModel> _logger;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private bool _recordingCamera;

    public WebcamViewModel(WebcamService webcam, IRecordingService recorder, ISettingsService settings, IDialogService dialogs, ILogger<WebcamViewModel> logger)
    {
        _webcam = webcam;
        _recorder = recorder;
        _settings = settings;
        _dialogs = dialogs;
        _logger = logger;
        _webcam.StateChanged += OnWebcamChanged;
        _recorder.Completed += OnRecordingCompleted;
        var overlays = settings.Current.Overlays;
        Shape = overlays.WebcamShape;
        BubbleSize = overlays.WebcamSize;
    }

    /// <inheritdoc />
    public override string Title => "Webcam";

    public ObservableCollection<WebcamInfo> Cameras { get; } = [];

    public IReadOnlyList<WebcamShape> Shapes { get; } = Enum.GetValues<WebcamShape>();

    public static double MinSize => OverlaySettings.MinWebcamSize;

    public static double MaxSize => OverlaySettings.MaxWebcamSize;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCameraCommand))]
    public partial WebcamInfo? SelectedCamera { get; set; }

    [ObservableProperty]
    public partial WebcamShape Shape { get; set; }

    [ObservableProperty]
    public partial int BubbleSize { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCameraCommand), nameof(CloseCameraCommand), nameof(RecordCameraCommand))]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Choose a camera to show it on screen.";

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowLastRecordingCommand))]
    public partial string? LastRecordingPath { get; set; }

    public override void OnNavigatedTo()
    {
        RefreshCameras();
        IsOpen = _webcam.IsOpen;
    }

    [RelayCommand]
    private void RefreshCameras()
    {
        Cameras.Clear();
        try
        {
            foreach (var camera in WebcamService.ListCameras())
            {
                Cameras.Add(camera);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or SharpGen.Runtime.SharpGenException)
        {
            ShowError("Cameras could not be listed.", ex);
            return;
        }

        string? saved = _settings.Current.Overlays.WebcamDeviceId;
        SelectedCamera = Cameras.FirstOrDefault(c => c.Id == saved) ?? Cameras.FirstOrDefault();
        if (Cameras.Count == 0)
        {
            Status = "No camera was found. Connect one and press Refresh.";
        }
    }

    private bool CanOpen() => SelectedCamera is not null && !IsOpen;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenCameraAsync()
    {
        try
        {
            _webcam.Open(SelectedCamera!);
            HasError = false;
            var (w, h) = _webcam.FrameSize;
            Status = $"{SelectedCamera!.Name} is on ({w} × {h}). Drag the bubble anywhere; screen and region recordings include it.";
            await SaveAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or SharpGen.Runtime.SharpGenException or InvalidOperationException)
        {
            ShowError("The camera could not be opened. Another app may be using it, or camera access is off in Windows privacy settings.", ex);
        }
    }

    private bool CanClose() => IsOpen;

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void CloseCamera() => _webcam.Close();

    private bool CanRecordCamera() => IsOpen && _recorder.Current is null;

    /// <summary>Records only the camera bubble, at its on-screen size.</summary>
    [RelayCommand(CanExecute = nameof(CanRecordCamera))]
    private async Task RecordCameraAsync()
    {
        if (_webcam.GetBubbleWindow() is not { } bubble)
        {
            return;
        }

        var recording = _settings.Current.Recording;
        var quality = RecordingQualityPresets.Find(recording.QualityPresetId) is { RateControl: not RateControlMode.Lossless } q ? q : RecordingQualityPresets.HighQuality;
        var request = new RecordingRequest(
            new WindowCaptureTarget(bubble),
            new CaptureOptions(CaptureBackend.WindowsGraphicsCapture, CaptureCursor: false, ShowCaptureBorder: false),
            ResolutionPreset.Native, 30, quality, VideoCodec.H264, BuildAudio());
        try
        {
            await _recorder.StartAsync(request).ConfigureAwait(true);
            _recordingCamera = true;
            HasError = false;
            Status = "Recording the camera. Use Stop on the floating toolbar or your stop shortcut.";
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or IOException
                                   or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or SharpGen.Runtime.SharpGenException)
        {
            ShowError("Camera recording could not start.", ex);
        }

        RecordCameraCommand.NotifyCanExecuteChanged();
    }

    private bool CanShowLastRecording() => LastRecordingPath is not null && File.Exists(LastRecordingPath);

    [RelayCommand(CanExecute = nameof(CanShowLastRecording))]
    private void ShowLastRecording() => _dialogs.ShowInFolder(LastRecordingPath!);

    partial void OnShapeChanged(WebcamShape value)
    {
        _webcam.ApplyShape(value, BubbleSize);
        _ = SaveAsync();
    }

    partial void OnBubbleSizeChanged(int value)
    {
        _webcam.ApplyShape(Shape, value);
        _ = SaveAsync();
    }

    public void Dispose()
    {
        _webcam.StateChanged -= OnWebcamChanged;
        _recorder.Completed -= OnRecordingCompleted;
    }

    private AudioRequest BuildAudio()
    {
        var audio = _settings.Current.Audio;
        var sources = new List<AudioSourceRequest>();
        if (audio.RecordMicrophone)
        {
            sources.Add(new AudioSourceRequest(AudioDeviceKind.Input, audio.MicrophoneDeviceId, audio.MicrophoneVolume));
        }

        return new AudioRequest(sources, audio.BitrateKbps);
    }

    private async Task SaveAsync()
    {
        var current = _settings.Current;
        var overlays = current.Overlays with
        {
            WebcamShape = Shape,
            WebcamSize = Math.Clamp(BubbleSize, OverlaySettings.MinWebcamSize, OverlaySettings.MaxWebcamSize),
            WebcamDeviceId = SelectedCamera?.Id ?? current.Overlays.WebcamDeviceId,
        };
        if (overlays == current.Overlays)
        {
            return;
        }

        try
        {
            await _settings.SaveAsync(current with { Overlays = overlays }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex);
        }
    }

    private void OnWebcamChanged(object? sender, EventArgs e)
    {
        IsOpen = _webcam.IsOpen;
        if (_webcam.LastError is { } error && !IsOpen)
        {
            HasError = true;
            Status = error;
        }
        else if (!IsOpen)
        {
            HasError = false;
            Status = "The camera is off.";
        }
    }

    private void OnRecordingCompleted(object? sender, RecordingResult result) => _dispatcher.InvokeAsync(() =>
    {
        RecordCameraCommand.NotifyCanExecuteChanged();
        if (!_recordingCamera)
        {
            return;
        }

        _recordingCamera = false;
        LastRecordingPath = result.Entry.FilePath;
        HasError = result.Reason is RecordingStopReason.CaptureFailed or RecordingStopReason.EncoderFailed;
        Status = HasError
            ? $"Camera recording stopped because of an error: {result.Error?.Message}"
            : $"Saved {Path.GetFileName(result.Entry.FilePath)} ({result.Entry.Duration:hh\\:mm\\:ss}).";
    });

    private void ShowError(string message, Exception ex)
    {
        LogError(ex, message);
        HasError = true;
        Status = $"{message} ({ex.Message})";
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private partial void LogError(Exception exception, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving webcam settings failed")]
    private partial void LogSaveFailed(Exception exception);
}
