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

        var menu = new ContextMenu();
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
