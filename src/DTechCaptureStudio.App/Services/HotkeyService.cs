using System.Windows.Interop;
using DTechCaptureStudio.Core.Settings;
using DTechCaptureStudio.Core.Shortcuts;
using DTechCaptureStudio.Platform.Windows.Interop;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.Services;

/// <summary>
/// Registers the global shortcuts from settings on a hidden message window and raises <see cref="Pressed"/>.
/// Re-registers whenever settings change; shortcuts another program already owns are reported, not retried.
/// </summary>
public sealed partial class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;

    private readonly ISettingsService _settings;
    private readonly ILogger<HotkeyService> _logger;
    private readonly HwndSource _window;
    private readonly List<int> _registered = [];

    public HotkeyService(ISettingsService settings, ILogger<HotkeyService> logger)
    {
        _settings = settings;
        _logger = logger;
        _window = new HwndSource(new HwndSourceParameters("DTech Capture Studio hotkeys") { ParentWindow = new nint(-3), Width = 0, Height = 0 });
        _window.AddHook(WndProc);
        _settings.Changed += OnSettingsChanged;
    }

    /// <summary>Raised on the UI thread when a registered shortcut is pressed.</summary>
    public event EventHandler<HotkeyAction>? Pressed;

    /// <summary>Shortcuts that could not be registered, as "Ctrl+Shift+R (Start or stop recording)".</summary>
    public IReadOnlyList<string> Conflicts { get; private set; } = [];

    /// <summary>Registers every configured shortcut. Returns the ones that failed.</summary>
    public IReadOnlyList<string> RegisterAll()
    {
        UnregisterAll();
        var conflicts = new List<string>();
        var shortcuts = _settings.Current.Shortcuts;
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            string text = shortcuts.For(action);
            if (text.Length == 0 || !HotkeyGesture.TryParse(text, out var gesture))
            {
                continue;
            }

            int id = (int)action + 1;
            if (WindowHelper.RegisterHotKey(_window.Handle, id, (int)gesture.Value.Modifiers, gesture.Value.VirtualKey))
            {
                _registered.Add(id);
            }
            else
            {
                conflicts.Add($"{gesture.Value} ({Describe(action)})");
                LogConflict(gesture.Value.ToString(), action);
            }
        }

        Conflicts = conflicts;
        return conflicts;
    }

    /// <summary>Plain-language name of an action.</summary>
    public static string Describe(HotkeyAction action) => action switch
    {
        HotkeyAction.StartStopRecording => "Start or stop recording",
        HotkeyAction.PauseResumeRecording => "Pause or resume recording",
        HotkeyAction.TakeScreenshot => "Take a screenshot",
        _ => "Turn on-screen drawing on or off",
    };

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        UnregisterAll();
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }

    private void UnregisterAll()
    {
        foreach (int id in _registered)
        {
            WindowHelper.UnregisterHotKey(_window.Handle, id);
        }

        _registered.Clear();
    }

    private void OnSettingsChanged(object? sender, AppSettings e) => _window.Dispatcher.InvokeAsync(() => RegisterAll());

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() is int id and > 0 && Enum.IsDefined((HotkeyAction)(id - 1)))
        {
            handled = true;
            Pressed?.Invoke(this, (HotkeyAction)(id - 1));
        }

        return 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shortcut {Gesture} for {Action} is already used by another program")]
    private partial void LogConflict(string gesture, HotkeyAction action);
}
