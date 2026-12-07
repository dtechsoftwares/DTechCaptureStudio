using System.Windows.Interop;
using System.Windows.Threading;
using DTechCaptureStudio.App.Overlays;
using DTechCaptureStudio.Capture.Webcam;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Settings;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>
/// Owns the open camera and its floating bubble. Frames arrive on the camera thread and are shown on the UI
/// thread; a frame is dropped while the previous one is still waiting, so a slow UI never builds a backlog.
/// </summary>
public sealed partial class WebcamService : IDisposable
{
    private readonly ISettingsService _settings;
    private readonly ILogger<WebcamService> _logger;
    private readonly Dispatcher _dispatcher;
    private WebcamSource? _source;
    private WebcamOverlayWindow? _window;
    private int _framePending;

    public WebcamService(ISettingsService settings, ILogger<WebcamService> logger)
    {
        _settings = settings;
        _logger = logger;
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// <summary>Raised on the UI thread when the camera opens, closes or fails.</summary>
    public event EventHandler? StateChanged;

    /// <summary>True while a camera is open.</summary>
    public bool IsOpen => _source is not null;

    /// <summary>Name of the open camera.</summary>
    public string? CameraName { get; private set; }

    /// <summary>Native size of the open camera's frames.</summary>
    public (int Width, int Height) FrameSize => _source is null ? (0, 0) : (_source.Width, _source.Height);

    /// <summary>Last error message, cleared when a camera opens.</summary>
    public string? LastError { get; private set; }

    /// <summary>The cameras connected now.</summary>
    public static IReadOnlyList<WebcamInfo> ListCameras() => WebcamSource.ListCameras();

    /// <summary>Opens <paramref name="camera"/> and shows the bubble, replacing any open camera.</summary>
    public void Open(WebcamInfo camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Close();
        var overlays = _settings.Current.Overlays;
        _source = WebcamSource.Open(camera.Id, _logger);
        CameraName = camera.Name;
        LastError = null;
        _window = new WebcamOverlayWindow(overlays.WebcamShape, overlays.WebcamSize);
        _window.Closed += OnWindowClosed;
        _source.FrameArrived += OnFrame;
        _source.Failed += OnFailed;
        _window.Show();
        _source.Start();
        LogOpened(camera.Name, _source.Width, _source.Height);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes the bubble's look.</summary>
    public void ApplyShape(WebcamShape shape, int size) => _window?.ApplyShape(shape, size);

    /// <summary>Describes the bubble window so it can be recorded on its own.</summary>
    public CaptureWindowInfo? GetBubbleWindow()
    {
        if (_window is null)
        {
            return null;
        }

        nint handle = new WindowInteropHelper(_window).Handle;
        var bounds = new ScreenRect((int)_window.Left, (int)_window.Top, (int)_window.ActualWidth, (int)_window.ActualHeight);
        return new CaptureWindowInfo(handle, _window.Title, "DTech Capture Studio", Environment.ProcessId, bounds, IsMinimized: false);
    }

    /// <summary>Closes the camera and the bubble.</summary>
    public void Close()
    {
        if (_source is null)
        {
            return;
        }

        var source = _source;
        var window = _window;
        _source = null;
        _window = null;
        CameraName = null;
        source.FrameArrived -= OnFrame;
        source.Failed -= OnFailed;
        source.Dispose();
        if (window is not null)
        {
            window.Closed -= OnWindowClosed;
            window.Close();
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => Close();

    private void OnFrame(object? sender, WebcamFrame frame)
    {
        if (Interlocked.Exchange(ref _framePending, 1) == 1)
        {
            return;
        }

        _dispatcher.BeginInvoke(() =>
        {
            Volatile.Write(ref _framePending, 0);
            _window?.ShowFrame(frame);
        }, DispatcherPriority.Render);
    }

    private void OnFailed(object? sender, Exception error)
    {
        LogFailed(error);
        _dispatcher.BeginInvoke(() =>
        {
            Close();
            LastError = $"The camera stopped: {error.Message}";
            StateChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    // The user closed the bubble from its menu.
    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (_window is not null)
        {
            _window.Closed -= OnWindowClosed;
            _window = null;
        }

        Close();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Camera opened: {Name} ({Width}x{Height})")]
    private partial void LogOpened(string name, int width, int height);

    [LoggerMessage(Level = LogLevel.Error, Message = "Camera failed")]
    private partial void LogFailed(Exception exception);
}
