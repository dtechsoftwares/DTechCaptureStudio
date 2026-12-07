using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DTechCaptureStudio.Capture.Webcam;
using DTechCaptureStudio.Core.Settings;

namespace DTechCaptureStudio.App.Overlays;

/// <summary>
/// Always-on-top camera bubble. It is an ordinary window, so screen and region recordings include it where
/// it sits; drag it to move, right-click to close. Window recordings do not include it.
/// </summary>
public sealed class WebcamOverlayWindow : Window
{
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _frame;
    private WriteableBitmap? _bitmap;

    public WebcamOverlayWindow(WebcamShape shape, int size)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        Title = "DTech camera";
        Cursor = Cursors.SizeAll;

        _frame = new Border
        {
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(3),
            Child = _image,
            ClipToBounds = true,
        };
        Content = _frame;
        ApplyShape(shape, size);

        var menu = new ContextMenu();
        var close = new MenuItem { Header = "Close camera" };
        close.Click += (_, _) => Close();
        menu.Items.Add(close);
        ContextMenu = menu;

        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 24;
        Top = area.Bottom - Height - 24;
    }

    /// <summary>Changes the bubble's shape and width (DIPs). Height follows a 4:3 or 1:1 aspect.</summary>
    public void ApplyShape(WebcamShape shape, int size)
    {
        Width = size;
        Height = shape == WebcamShape.Circle ? size : size * 3 / 4;
        double radius = shape == WebcamShape.Circle ? size / 2.0 : 16;
        _frame.CornerRadius = new CornerRadius(radius);
        _image.Clip = new RectangleGeometry(new Rect(0, 0, Width - 6, Height - 6), radius - 3, radius - 3);
    }

    /// <summary>Shows a frame; call on the UI thread.</summary>
    public void ShowFrame(WebcamFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_bitmap is null || _bitmap.PixelWidth != frame.Width || _bitmap.PixelHeight != frame.Height)
        {
            _bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null);
            _image.Source = _bitmap;
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.Pixels, frame.Stride, 0);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        DragMove();
    }
}
