using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.App.Overlays;

/// <summary>
/// Large "3, 2, 1" shown in the middle of the screen before recording starts. Click-through and excluded
/// from capture, so it never appears in the video. Press Esc in the app or the Cancel button to cancel.
/// </summary>
public sealed class CountdownOverlayWindow : Window
{
    private readonly TextBlock _number;
    private readonly TextBlock _hint;

    public CountdownOverlayWindow(Action cancel)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Width = 260;
        Height = 300;
        Title = "DTech recording countdown";

        _number = new TextBlock
        {
            FontSize = 120,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
        };
        _hint = new TextBlock
        {
            Text = "Recording starts",
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0xD0, 0xD4, 0xDC)),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var cancelButton = new Button
        {
            Content = "Cancel",
            Margin = new Thickness(0, 14, 0, 0),
            Padding = new Thickness(18, 6, 18, 6),
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            Focusable = false,
        };
        cancelButton.Click += (_, _) => cancel();

        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(_hint);
        panel.Children.Add(_number);
        panel.Children.Add(cancelButton);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x12, 0x14, 0x1A)),
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(24),
            Child = panel,
        };

        Left = SystemParameters.PrimaryScreenWidth / 2 - Width / 2;
        Top = SystemParameters.PrimaryScreenHeight / 2 - Height / 2;
        SourceInitialized += (_, _) => WindowHelper.TryExcludeFromCapture(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Shows <paramref name="secondsLeft"/> with a short pop animation.</summary>
    public void ShowNumber(int secondsLeft)
    {
        _number.Text = secondsLeft.ToString(System.Globalization.CultureInfo.CurrentCulture);
        var pop = new DoubleAnimation(1.35, 1.0, TimeSpan.FromMilliseconds(250)) { EasingFunction = new QuadraticEase() };
        var scale = (ScaleTransform)_number.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }
}
