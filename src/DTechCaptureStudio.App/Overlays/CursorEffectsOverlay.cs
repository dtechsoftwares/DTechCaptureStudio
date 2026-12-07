using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.App.Overlays;

/// <summary>
/// Draws a soft highlight around the mouse pointer and an expanding ring on each click, using small
/// click-through topmost windows. They are real windows, so screen and region recordings include them.
/// </summary>
public sealed class CursorEffectsOverlay : IDisposable
{
    private const int HighlightSize = 72;
    private const int RingSize = 96;

    private readonly DispatcherTimer _timer;
    private Window? _highlight;
    private bool _wasLeft;
    private bool _wasRight;

    public CursorEffectsOverlay()
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
        _timer.Stop();
    }

    public bool HighlightCursor { get; private set; }

    public bool ShowClicks { get; private set; }

    /// <summary>Turns the effects on or off.</summary>
    public void Configure(bool highlightCursor, bool showClicks)
    {
        HighlightCursor = highlightCursor;
        ShowClicks = showClicks;
        if (!highlightCursor && _highlight is not null)
        {
            _highlight.Close();
            _highlight = null;
        }

        if (highlightCursor || showClicks)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _highlight?.Close();
    }

    private static Window CreateWindow(UIElement content, int size)
    {
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            Content = new System.Windows.Controls.Viewbox { Child = content, Width = size, Height = size },
            Width = size,
            Height = size,
        };
        window.SourceInitialized += (_, _) => WindowHelper.MakeClickThrough(new WindowInteropHelper(window).Handle);
        return window;
    }

    private static void Place(Window window, int x, int y, int size) =>
        WindowHelper.SetBoundsTopmost(new WindowInteropHelper(window).EnsureHandle(), new ScreenRect(x - (size / 2), y - (size / 2), size, size));

    private void Tick()
    {
        var (x, y) = WindowHelper.GetCursorPosition();
        if (HighlightCursor)
        {
            if (_highlight is null)
            {
                var dot = new Ellipse
                {
                    Width = HighlightSize,
                    Height = HighlightSize,
                    Fill = new RadialGradientBrush(Color.FromArgb(0x90, 0xFF, 0xD6, 0x00), Color.FromArgb(0x00, 0xFF, 0xD6, 0x00)),
                };
                _highlight = CreateWindow(dot, HighlightSize);
                _highlight.Show();
            }

            Place(_highlight, x, y, HighlightSize);
        }

        var (left, right) = WindowHelper.GetMouseButtons();
        if (ShowClicks && ((left && !_wasLeft) || (right && !_wasRight)))
        {
            ShowRing(x, y, left ? Color.FromRgb(0x29, 0x8D, 0xFF) : Color.FromRgb(0xFF, 0x52, 0x52));
        }

        _wasLeft = left;
        _wasRight = right;
    }

    private static void ShowRing(int x, int y, Color color)
    {
        var ring = new Ellipse { Width = RingSize, Height = RingSize, Stroke = new SolidColorBrush(color), StrokeThickness = 5 };
        var scale = new ScaleTransform(0.2, 0.2, RingSize / 2.0, RingSize / 2.0);
        ring.RenderTransform = scale;
        var window = CreateWindow(ring, RingSize);
        Place(window, x, y, RingSize);
        window.Show();

        var duration = TimeSpan.FromMilliseconds(450);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.2, 1, duration));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.2, 1, duration));
        var fade = new DoubleAnimation(1, 0, duration);
        fade.Completed += (_, _) => window.Close();
        ring.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
