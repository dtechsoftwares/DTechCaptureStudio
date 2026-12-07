using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using H.NotifyIcon;

namespace DTechCaptureStudio.App.Services;

/// <summary>Owns the system tray icon and its menu.</summary>
public sealed class TrayIconService : IDisposable
{
    private TaskbarIcon? _icon;

    /// <summary>Raised when the user asks to show the main window.</summary>
    public event EventHandler? ShowRequested;

    /// <summary>Raised when the user chooses Exit from the tray menu.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Raised when the user chooses Start/Stop recording from the tray menu.</summary>
    public event EventHandler? RecordRequested;

    /// <summary>Raised when the user chooses Take screenshot from the tray menu.</summary>
    public event EventHandler? ScreenshotRequested;

    /// <summary>Raised when the user chooses Recordings library from the tray menu.</summary>
    public event EventHandler? LibraryRequested;

    private MenuItem? _recordItem;

    /// <summary>Creates the tray icon. Safe to call more than once.</summary>
    public void Initialize(string toolTip)
    {
        if (_icon is not null)
        {
            return;
        }

        var open = new MenuItem { Header = "Open DTECH CAPTURE STUDIO" };
        open.Click += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);
        var exit = new MenuItem { Header = "Exit" };
        exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _recordItem = new MenuItem { Header = "Start recording" };
        _recordItem.Click += (_, _) => RecordRequested?.Invoke(this, EventArgs.Empty);
        var screenshot = new MenuItem { Header = "Take screenshot" };
        screenshot.Click += (_, _) => ScreenshotRequested?.Invoke(this, EventArgs.Empty);
        var library = new MenuItem { Header = "Recordings library" };
        library.Click += (_, _) => LibraryRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenu();
        menu.Items.Add(_recordItem);
        menu.Items.Add(screenshot);
        menu.Items.Add(library);
        menu.Items.Add(new Separator());
        menu.Items.Add(open);
        menu.Items.Add(new Separator());
        menu.Items.Add(exit);

        _icon = new TaskbarIcon
        {
            ToolTipText = toolTip,
            IconSource = new BitmapImage(new Uri("pack://application:,,,/DTechCaptureStudio;component/Assets/app.ico", UriKind.Absolute)),
            ContextMenu = menu,
            NoLeftClickDelay = true,
        };
        _icon.TrayLeftMouseUp += (_, _) => ShowRequested?.Invoke(this, EventArgs.Empty);
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    /// <summary>Switches the menu and tooltip between idle and recording.</summary>
    public void SetRecording(bool recording)
    {
        if (_recordItem is not null)
        {
            _recordItem.Header = recording ? "Stop recording" : "Start recording";
        }

        if (_icon is not null)
        {
            _icon.ToolTipText = recording ? "DTECH CAPTURE STUDIO (recording)" : "DTECH CAPTURE STUDIO";
        }
    }

    /// <summary>Shows a balloon notification from the tray icon.</summary>
    public void Notify(string title, string message) =>
        _icon?.ShowNotification(title, message);

    /// <inheritdoc />
    public void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
    }
}
