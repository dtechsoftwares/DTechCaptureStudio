using System.Globalization;
using System.Windows.Threading;
using DTechCaptureStudio.App.Overlays;
using DTechCaptureStudio.App.ViewModels;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Shortcuts;
using DTechCaptureStudio.Platform.Windows.Interop;
using DTechCaptureStudio.Recording;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>
/// Connects the global shortcuts, the floating recording toolbar, cursor effects and the drawing layer to the
/// recorder. Lives for the whole app; call <see cref="Initialize"/> once the main window exists.
/// </summary>
public sealed partial class StudioController : IDisposable
{
    private readonly HotkeyService _hotkeys;
    private readonly IRecordingService _recorder;
    private readonly INavigationService _navigation;
    private readonly IMonitorService _monitors;
    private readonly ScreenshotService _screenshots;
    private readonly ISettingsService _settings;
    private readonly TrayIconService _tray;
    private readonly ILogger<StudioController> _logger;
    private readonly CursorEffectsOverlay _cursorEffects = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _toolbarTimer;
    private RecordingToolbarWindow? _toolbar;
    private DrawingOverlayWindow? _drawing;
    private bool _takingScreenshot;
    private bool _minimizedForRecording;

    public StudioController(
        HotkeyService hotkeys, IRecordingService recorder, INavigationService navigation, IMonitorService monitors,
        ScreenshotService screenshots, ISettingsService settings, TrayIconService tray, ILogger<StudioController> logger)
    {
        _hotkeys = hotkeys;
        _recorder = recorder;
        _navigation = navigation;
        _monitors = monitors;
        _screenshots = screenshots;
        _settings = settings;
        _tray = tray;
        _logger = logger;
        _toolbarTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => UpdateToolbar(), _dispatcher);
        _toolbarTimer.Stop();
    }

    /// <summary>Registers shortcuts and starts listening to the recorder. Returns shortcut conflicts.</summary>
    public IReadOnlyList<string> Initialize()
    {
        _hotkeys.Pressed += OnHotkey;
        _recorder.Started += OnRecordingStarted;
        _recorder.Completed += OnRecordingCompleted;
        var conflicts = _hotkeys.RegisterAll();
        if (conflicts.Count > 0)
        {
            _tray.Notify("Some shortcuts are in use", $"Another program already uses: {string.Join(", ", conflicts)}. Change them in Settings.");
        }

        return conflicts;
    }

    /// <summary>Shows or hides the drawing layer on the monitor under the mouse pointer.</summary>
    public void ToggleDrawing()
    {
        if (_drawing is not null)
        {
            _drawing.Close();
            return;
        }

        var monitor = MonitorUnderCursor();
        if (monitor is null)
        {
            return;
        }

        _drawing = new DrawingOverlayWindow(monitor);
        _drawing.Closed += (_, _) => _drawing = null;
        _drawing.Show();
    }

    /// <summary>Captures the monitor under the mouse pointer and reports the result in the tray.</summary>
    public async Task TakeScreenshotAsync()
    {
        if (_takingScreenshot)
        {
            return;
        }

        var monitor = MonitorUnderCursor();
        if (monitor is null)
        {
            return;
        }

        _takingScreenshot = true;
        try
        {
            int delay = _settings.Current.Screenshots.DelaySeconds;
            if (delay > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(true);
            }

            var result = await _screenshots.CaptureAsync(new MonitorCaptureTarget(monitor)).ConfigureAwait(true);
            _tray.Notify("Screenshot saved", result.CopiedToClipboard
                ? $"{Path.GetFileName(result.FilePath)} (also copied to the clipboard)"
                : Path.GetFileName(result.FilePath));
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or IOException or UnauthorizedAccessException
                                   or NotSupportedException or System.Runtime.InteropServices.COMException or SharpGen.Runtime.SharpGenException)
        {
            LogScreenshotFailed(ex);
            _tray.Notify("Screenshot failed", ex.Message);
        }
        finally
        {
            _takingScreenshot = false;
        }
    }

    public void Dispose()
    {
        _hotkeys.Pressed -= OnHotkey;
        _recorder.Started -= OnRecordingStarted;
        _recorder.Completed -= OnRecordingCompleted;
        _toolbarTimer.Stop();
        _toolbar?.Close();
        _drawing?.Close();
        _cursorEffects.Dispose();
    }

    private void OnHotkey(object? sender, HotkeyAction action)
    {
        LogHotkey(action);
        switch (action)
        {
            case HotkeyAction.StartStopRecording:
                _ = StartOrStopAsync();
                break;
            case HotkeyAction.PauseResumeRecording:
                PauseOrResume();
                break;
            case HotkeyAction.TakeScreenshot:
                _ = TakeScreenshotAsync();
                break;
            case HotkeyAction.ToggleDrawing:
                ToggleDrawing();
                break;
        }
    }

    /// <summary>True while a recording is in progress (including paused).</summary>
    public bool IsRecording => _recorder.Current is not null;

    /// <summary>
    /// Stops the current recording and waits until the file is finished and in the library (at most
    /// <paramref name="timeout"/>). Returns false if it did not finish in time.
    /// </summary>
    public async Task<bool> StopAndWaitAsync(TimeSpan timeout)
    {
        if (_recorder.Current is not { } session)
        {
            return true;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnDone(object? sender, RecordingResult result) => done.TrySetResult();
        _recorder.Completed += OnDone;
        try
        {
            await session.StopAsync().ConfigureAwait(true);
            return await Task.WhenAny(done.Task, Task.Delay(timeout)).ConfigureAwait(true) == done.Task;
        }
        finally
        {
            _recorder.Completed -= OnDone;
        }
    }

    /// <summary>Starts recording with the open recording page's choices (or the screen), or stops the current recording.</summary>
    public async Task StartOrStopAsync()
    {
        if (_recorder.Current is { } session)
        {
            await session.StopAsync().ConfigureAwait(true);
            return;
        }

        // Use the recording page that is open; otherwise record the screen with that page's choices.
        if (_navigation.CurrentPage is not CaptureViewModel page)
        {
            _navigation.NavigateTo(PageKey.RecordScreen);
            page = (CaptureViewModel)_navigation.CurrentPage!;
        }

        if (page.CancelCountdownCommand.CanExecute(null))
        {
            page.CancelCountdownCommand.Execute(null);
        }
        else if (page.RecordCommand.CanExecute(null))
        {
            await page.RecordCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
        else
        {
            _tray.Notify("Recording did not start", "Choose what to record on the recording page first.");
        }
    }

    private void PauseOrResume()
    {
        if (_recorder.Current is not { } session)
        {
            return;
        }

        if (session.State == RecordingState.Paused)
        {
            session.Resume();
        }
        else if (session.State == RecordingState.Recording)
        {
            session.Pause();
        }

        UpdateToolbar();
    }

    private void OnRecordingStarted(object? sender, RecordingSession session) => _dispatcher.InvokeAsync(() =>
    {
        var overlays = _settings.Current.Overlays;
        _cursorEffects.Configure(overlays.HighlightCursor, overlays.ShowClicks);
        _toolbar ??= new RecordingToolbarWindow(PauseOrResume, () => _ = _recorder.Current?.StopAsync(), ToggleDrawing);
        _toolbar.Show();
        _toolbarTimer.Start();
        _tray.SetRecording(true);
        UpdateToolbar();

        if (_settings.Current.Recording.MinimizeWhileRecording
            && System.Windows.Application.Current?.MainWindow is { IsVisible: true } main
            && main.WindowState != System.Windows.WindowState.Minimized)
        {
            main.WindowState = System.Windows.WindowState.Minimized;
            _minimizedForRecording = true;
        }
    });

    private void OnRecordingCompleted(object? sender, RecordingResult result) => _dispatcher.InvokeAsync(() =>
    {
        _toolbarTimer.Stop();
        _cursorEffects.Configure(false, false);
        _toolbar?.Close();
        _toolbar = null;
        _drawing?.Close();
        _tray.SetRecording(false);

        if (_minimizedForRecording)
        {
            _minimizedForRecording = false;
            if (System.Windows.Application.Current?.MainWindow is MainWindow main && main.IsVisible)
            {
                main.BringToFront();
            }
        }

        var entry = result.Entry;
        if (File.Exists(entry.FilePath))
        {
            string size = entry.SizeBytes >= 1L << 30 ? $"{entry.SizeBytes / (double)(1L << 30):0.0} GB" : $"{entry.SizeBytes / (double)(1L << 20):0.0} MB";
            string length = entry.Duration.TotalHours >= 1 ? entry.Duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : entry.Duration.ToString(@"m\:ss", CultureInfo.InvariantCulture);
            _tray.Notify(
                result.Error is null ? "Recording saved" : "Recording stopped early",
                $"{Path.GetFileName(entry.FilePath)} · {length} · {size}. It is in the Recordings Library.");
        }
        else if (result.Error is not null)
        {
            _tray.Notify("Recording failed", result.Error.Message);
        }
    });

    private void UpdateToolbar()
    {
        if (_toolbar is not null && _recorder.Current is { } session)
        {
            _toolbar.Update(session.GetProgress().Duration, session.State == RecordingState.Paused);
        }
    }

    private DisplayMonitor? MonitorUnderCursor()
    {
        var monitors = _monitors.GetMonitors();
        (int x, int y) = WindowHelper.GetCursorPosition();
        return monitors.FirstOrDefault(m => x >= m.Bounds.X && x < m.Bounds.X + m.Bounds.Width && y >= m.Bounds.Y && y < m.Bounds.Y + m.Bounds.Height)
               ?? (monitors.Count > 0 ? monitors[0] : null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Shortcut pressed: {Action}")]
    private partial void LogHotkey(HotkeyAction action);

    [LoggerMessage(Level = LogLevel.Error, Message = "Screenshot failed")]
    private partial void LogScreenshotFailed(Exception exception);
}
