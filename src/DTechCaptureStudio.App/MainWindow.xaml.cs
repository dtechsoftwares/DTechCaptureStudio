using System.ComponentModel;
using System.Windows;
using DTechCaptureStudio.App.ViewModels;

namespace DTechCaptureStudio.App;

/// <summary>Main application window. Holds no logic beyond window chrome behaviour.</summary>
public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly Func<bool> _shouldHideOnClose;

    public MainWindow(MainViewModel viewModel, Func<bool> shouldHideOnClose)
    {
        InitializeComponent();
        DataContext = viewModel;
        _shouldHideOnClose = shouldHideOnClose;
    }

    /// <summary>Set when the app is really exiting, so closing is not turned into hiding.</summary>
    public bool IsExiting { get; set; }

    /// <summary>Raised when the window was hidden to the tray instead of closing.</summary>
    public event EventHandler? HiddenToTray;

    /// <summary>Brings the window back from the tray or minimized state.</summary>
    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _restoreState;
        }

        Activate();
    }

    private WindowState _restoreState = WindowState.Maximized;

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            _restoreState = WindowState;
        }

        base.OnStateChanged(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsExiting && _shouldHideOnClose())
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.OnClosing(e);
    }
}
