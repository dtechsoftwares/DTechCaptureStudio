using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DTechCaptureStudio.App.Views;

/// <summary>
/// Simple player for a recording: play/pause (Space), seek bar, ±5 s (Left/Right), volume, full screen (F or
/// double-click, Esc to leave). Uses Windows' own decoders through MediaElement.
/// </summary>
public sealed class PlayerWindow : Window
{
    private readonly MediaElement _media;
    private readonly Slider _seek;
    private readonly TextBlock _time;
    private readonly Button _playPause;
    private readonly DispatcherTimer _timer;
    private readonly Grid _controls;
    private bool _playing;
    private bool _dragging;

    public PlayerWindow(string filePath, string title)
    {
        Title = title;
        Width = 1024;
        Height = 640;
        MinWidth = 480;
        MinHeight = 320;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _media = new MediaElement
        {
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close,
            Stretch = Stretch.Uniform,
            Source = new Uri(filePath),
            Volume = 0.8,
        };
        _media.MediaOpened += OnOpened;
        _media.MediaEnded += (_, _) => SetPlaying(false);
        _media.MediaFailed += (_, e) => MessageBox.Show(this,
            $"This video cannot be played: {e.ErrorException.Message}\n\nHEVC videos need the HEVC Video Extensions from the Microsoft Store.",
            "Playback", MessageBoxButton.OK, MessageBoxImage.Warning);
        _media.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                ToggleFullScreen();
            }
            else
            {
                TogglePlay();
            }
        };

        _playPause = new Button { Content = "Play", Width = 72, Margin = new Thickness(0, 0, 8, 0), Focusable = false };
        _playPause.Click += (_, _) => TogglePlay();
        _seek = new Slider { Minimum = 0, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        _seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        _seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            _dragging = false;
            _media.Position = TimeSpan.FromSeconds(_seek.Value);
        }));
        _seek.ValueChanged += (_, _) =>
        {
            if (!_dragging && Math.Abs(_seek.Value - _media.Position.TotalSeconds) > 0.5)
            {
                _media.Position = TimeSpan.FromSeconds(_seek.Value);
            }

            UpdateTime();
        };
        _time = new TextBlock { Foreground = Brushes.White, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, MinWidth = 110 };
        var volume = new Slider { Minimum = 0, Maximum = 1, Value = 0.8, Width = 90, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        volume.ValueChanged += (_, e) => _media.Volume = e.NewValue;
        var fullScreen = new Button { Content = "Full screen", Margin = new Thickness(8, 0, 0, 0), Focusable = false };
        fullScreen.Click += (_, _) => ToggleFullScreen();

        _controls = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x24)), Height = 44 };
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 0, 6) };
        left.Children.Add(_playPause);
        _controls.Children.Add(left);
        Grid.SetColumn(_seek, 1);
        _controls.Children.Add(_seek);
        Grid.SetColumn(_time, 2);
        _controls.Children.Add(_time);
        Grid.SetColumn(volume, 3);
        _controls.Children.Add(volume);
        Grid.SetColumn(fullScreen, 4);
        fullScreen.Margin = new Thickness(8, 6, 8, 6);
        _controls.Children.Add(fullScreen);

        var root = new DockPanel();
        DockPanel.SetDock(_controls, Dock.Bottom);
        root.Children.Add(_controls);
        root.Children.Add(_media);
        Content = root;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) =>
        {
            if (!_dragging)
            {
                _seek.Value = _media.Position.TotalSeconds;
            }
        }, Dispatcher);
        Loaded += (_, _) => _media.Play();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _media.Close();
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Space:
                TogglePlay();
                e.Handled = true;
                break;
            case Key.Left:
                _media.Position = TimeSpan.FromSeconds(Math.Max(0, _media.Position.TotalSeconds - 5));
                e.Handled = true;
                break;
            case Key.Right:
                _media.Position += TimeSpan.FromSeconds(5);
                e.Handled = true;
                break;
            case Key.F:
                ToggleFullScreen();
                e.Handled = true;
                break;
            case Key.Escape when WindowStyle == WindowStyle.None:
                ToggleFullScreen();
                e.Handled = true;
                break;
        }
    }

    private void OnOpened(object? sender, RoutedEventArgs e)
    {
        if (_media.NaturalDuration.HasTimeSpan)
        {
            _seek.Maximum = _media.NaturalDuration.TimeSpan.TotalSeconds;
        }

        SetPlaying(true);
        _timer.Start();
    }

    private void TogglePlay()
    {
        if (_playing)
        {
            _media.Pause();
            SetPlaying(false);
        }
        else
        {
            if (_seek.Maximum > 0 && _media.Position.TotalSeconds >= _seek.Maximum - 0.1)
            {
                _media.Position = TimeSpan.Zero;
            }

            _media.Play();
            SetPlaying(true);
        }
    }

    private void SetPlaying(bool playing)
    {
        _playing = playing;
        _playPause.Content = playing ? "Pause" : "Play";
    }

    private void ToggleFullScreen()
    {
        bool full = WindowStyle != WindowStyle.None;
        WindowStyle = full ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        WindowState = full ? WindowState.Maximized : WindowState.Normal;
        _controls.Visibility = full ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateTime()
    {
        string Format(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
        _time.Text = $"{Format(TimeSpan.FromSeconds(_seek.Value))} / {Format(TimeSpan.FromSeconds(_seek.Maximum))}";
    }
}
