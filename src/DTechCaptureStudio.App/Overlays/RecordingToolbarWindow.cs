using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.App.Overlays;

/// <summary>
/// Small floating bar shown while recording: elapsed time, pause or resume, stop and drawing. It is excluded
/// from every capture, so it never appears in recordings or screenshots. Drag it by its background.
/// </summary>
public sealed class RecordingToolbarWindow : Window
{
    private readonly TextBlock _time;
    private readonly Button _pause;

    public RecordingToolbarWindow(Action pauseOrResume, Action stop, Action toggleDrawing)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "DTech recording controls";

        _time = new TextBlock { Text = "00:00:00", Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _pause = MakeButton("Pause", pauseOrResume);
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(_time);
        panel.Children.Add(_pause);
        panel.Children.Add(MakeButton("Stop", stop));
        panel.Children.Add(MakeButton("Draw", toggleDrawing));
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1E, 0x1E, 0x24)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 8, 8),
            Child = panel,
        };

        var area = SystemParameters.WorkArea;
        Left = area.Left + ((area.Width - 320) / 2);
        Top = area.Top + 12;
        SourceInitialized += (_, _) => WindowHelper.TryExcludeFromCapture(new WindowInteropHelper(this).Handle);
    }

    public void Update(TimeSpan elapsed, bool paused)
    {
        _time.Text = elapsed.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        _time.Foreground = paused ? Brushes.Orange : Brushes.White;
        _pause.Content = paused ? "Resume" : "Pause";
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        DragMove();
    }

    private static Button MakeButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(10, 4, 10, 4),
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = false,
        };
        button.Click += (_, _) => action();
        return button;
    }
}
