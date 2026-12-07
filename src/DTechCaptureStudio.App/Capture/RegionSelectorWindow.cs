using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.App.Capture;

/// <summary>
/// Full-monitor overlay for drawing a capture region. Drag to draw, Enter or double-click to accept, Esc to cancel.
/// The overlay is placed in physical pixels and excluded from capture, so it never appears in recordings.
/// </summary>
public sealed class RegionSelectorWindow : Window
{
    private readonly DisplayMonitor _monitor;
    private readonly Canvas _canvas = new();
    private readonly Rectangle _selection;
    private readonly TextBlock _sizeLabel;
    private Point? _dragStart;
    private Rect _selectionDip;

    public RegionSelectorWindow(DisplayMonitor monitor, ScreenRect? initial)
    {
        _monitor = monitor;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = "Select capture region";

        var accent = (Brush)Application.Current.FindResource("AccentBrush");
        _selection = new Rectangle
        {
            Stroke = accent,
            StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            Visibility = Visibility.Collapsed,
        };
        _sizeLabel = new TextBlock
        {
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
            Padding = new Thickness(6, 2, 6, 2),
            Visibility = Visibility.Collapsed,
        };
        var hint = new TextBlock
        {
            Text = $"{monitor.FriendlyName}: drag to select an area. Enter or double-click to accept, Esc to cancel.",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
            Padding = new Thickness(10, 6, 10, 6),
            FontSize = 14,
        };
        Canvas.SetLeft(hint, 16);
        Canvas.SetTop(hint, 16);
        _canvas.Children.Add(_selection);
        _canvas.Children.Add(_sizeLabel);
        _canvas.Children.Add(hint);
        Content = _canvas;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            WindowHelper.SetBoundsTopmost(hwnd, monitor.Bounds);
            WindowHelper.TryExcludeFromCapture(hwnd);
        };
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
            if (initial is { } r)
            {
                var scale = PixelScale();
                SetSelection(new Rect(r.X / scale.X, r.Y / scale.Y, r.Width / scale.X, r.Height / scale.Y));
            }
        };
    }

    /// <summary>The accepted region relative to the monitor in physical pixels, or null if cancelled.</summary>
    public ScreenRect? Result { get; private set; }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2 && _selection.Visibility == Visibility.Visible)
        {
            Accept();
            return;
        }

        _dragStart = e.GetPosition(_canvas);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragStart is { } start && e.LeftButton == MouseButtonState.Pressed)
        {
            SetSelection(new Rect(start, e.GetPosition(_canvas)));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _dragStart = null;
        ReleaseMouseCapture();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Result = null;
            Close();
        }
        else if (e.Key == Key.Enter && _selection.Visibility == Visibility.Visible)
        {
            Accept();
        }
    }

    private void SetSelection(Rect rect)
    {
        _selectionDip = rect;
        Canvas.SetLeft(_selection, rect.X);
        Canvas.SetTop(_selection, rect.Y);
        _selection.Width = rect.Width;
        _selection.Height = rect.Height;
        _selection.Visibility = Visibility.Visible;

        var physical = ToPhysical(rect);
        _sizeLabel.Text = $"{physical.Width & ~1} × {physical.Height & ~1}";
        Canvas.SetLeft(_sizeLabel, rect.X);
        Canvas.SetTop(_sizeLabel, Math.Max(0, rect.Y - 26));
        _sizeLabel.Visibility = Visibility.Visible;
    }

    private void Accept()
    {
        var physical = ToPhysical(_selectionDip);
        var normalized = RegionMath.NormalizeForMonitor(physical.Offset(_monitor.Bounds.X, _monitor.Bounds.Y), _monitor.Bounds);
        if (normalized is null)
        {
            _sizeLabel.Text = $"Too small: at least {RegionMath.MinimumSize} × {RegionMath.MinimumSize} pixels";
            return;
        }

        Result = normalized;
        Close();
    }

    private ScreenRect ToPhysical(Rect dip)
    {
        var scale = PixelScale();
        return new ScreenRect(
            (int)Math.Round(dip.X * scale.X), (int)Math.Round(dip.Y * scale.Y),
            (int)Math.Round(dip.Width * scale.X), (int)Math.Round(dip.Height * scale.Y));
    }

    private Vector PixelScale()
    {
        var matrix = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        return new Vector(matrix.M11, matrix.M22);
    }
}
