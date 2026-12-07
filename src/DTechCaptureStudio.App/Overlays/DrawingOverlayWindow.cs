using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.App.Overlays;

/// <summary>
/// Transparent drawing layer over one monitor. Drawings are part of screen recordings because the layer is a
/// normal window. Keys: 1 to 5 change colour, H highlighter, E eraser, C clear, Esc stop drawing.
/// </summary>
public sealed class DrawingOverlayWindow : Window
{
    private static readonly Color[] Palette =
    [
        Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromRgb(0xFF, 0xCC, 0x00), Color.FromRgb(0x34, 0xC7, 0x59),
        Color.FromRgb(0x0A, 0x84, 0xFF), Colors.White,
    ];

    private readonly InkCanvas _ink;
    private readonly TextBlock _hint;
    private Color _color = Palette[0];
    private bool _highlighter;

    public DrawingOverlayWindow(DisplayMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        // Almost transparent so the window still receives pen and mouse input.
        Background = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Title = "DTech drawing";

        _ink = new InkCanvas { Background = Brushes.Transparent, Cursor = Cursors.Pen };
        _hint = new TextBlock
        {
            Text = "Drawing: 1–5 colours · H highlighter · E eraser · C clear · Esc to stop",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 16, 0, 0),
            IsHitTestVisible = false,
        };
        var grid = new Grid();
        grid.Children.Add(_ink);
        grid.Children.Add(_hint);
        Content = grid;
        ApplyPen();

        SourceInitialized += (_, _) => WindowHelper.SetBoundsTopmost(new WindowInteropHelper(this).Handle, monitor.Bounds);
        Loaded += (_, _) =>
        {
            Activate();
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1)) { BeginTime = TimeSpan.FromSeconds(3) };
            _hint.BeginAnimation(OpacityProperty, fade);
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.C:
                _ink.Strokes.Clear();
                break;
            case Key.E:
                _ink.EditingMode = _ink.EditingMode == InkCanvasEditingMode.EraseByStroke ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.EraseByStroke;
                break;
            case Key.H:
                _highlighter = !_highlighter;
                ApplyPen();
                break;
            case >= Key.D1 and <= Key.D5:
                _color = Palette[e.Key - Key.D1];
                ApplyPen();
                break;
        }
    }

    private void ApplyPen()
    {
        _ink.EditingMode = InkCanvasEditingMode.Ink;
        _ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = _highlighter ? Color.FromArgb(0x80, _color.R, _color.G, _color.B) : _color,
            Width = _highlighter ? 18 : 4,
            Height = _highlighter ? 18 : 4,
            IsHighlighter = _highlighter,
            FitToCurve = true,
        };
    }
}
