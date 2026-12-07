using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DTechCaptureStudio.App.ViewModels;

namespace DTechCaptureStudio.App.Views;

/// <summary>Drives the preview player and draws the kept parts of the timeline; editing logic lives in the view model.</summary>
public partial class EditorView : UserControl
{
    private readonly DispatcherTimer _timer;
    private EditorViewModel? _vm;
    private bool _playing;
    private bool _updatingSlider;

    public EditorView()
    {
        InitializeComponent();
        Focusable = true;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => SyncFromPlayer(), Dispatcher);
        Player.MediaOpened += (_, _) =>
        {
            Seek.Maximum = Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan.TotalSeconds : 0;
            Player.Pause();
            Player.Position = TimeSpan.Zero;
            DrawSegments();
        };
        Player.MediaEnded += (_, _) => SetPlaying(false);
        PlayButton.Click += (_, _) => TogglePlay();
        Seek.ValueChanged += (_, e) =>
        {
            if (!_updatingSlider)
            {
                Player.Position = TimeSpan.FromSeconds(e.NewValue);
                if (_vm is not null)
                {
                    _vm.Playhead = Player.Position;
                }
            }
        };
        SegmentsCanvas.SizeChanged += (_, _) => DrawSegments();
        DataContextChanged += (_, _) => Attach(DataContext as EditorViewModel);
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            Player.Pause();
            SetPlaying(false);
        };
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPreviewKeyDown(e);
        if (e.OriginalSource is TextBox || _vm?.HasVideo != true)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Space:
                TogglePlay();
                e.Handled = true;
                break;
            case Key.Left:
                Step(-1);
                e.Handled = true;
                break;
            case Key.Right:
                Step(1);
                e.Handled = true;
                break;
            case Key.I:
                _vm.MarkInCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.O:
                _vm.MarkOutCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void Attach(EditorViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.TimelineChanged -= OnTimelineChanged;
            _vm.SeekRequested -= OnSeekRequested;
        }

        _vm = vm;
        if (_vm is not null)
        {
            _vm.TimelineChanged += OnTimelineChanged;
            _vm.SeekRequested += OnSeekRequested;
        }
    }

    private void OnTimelineChanged(object? sender, EventArgs e) => DrawSegments();

    private void OnSeekRequested(object? sender, TimeSpan t) => Player.Position = t;

    private void OnStepBack(object sender, RoutedEventArgs e) => Step(-1);

    private void OnStepForward(object sender, RoutedEventArgs e) => Step(1);

    private void Step(int frames)
    {
        if (_playing)
        {
            TogglePlay();
        }

        double fps = _vm?.Info?.FramesPerSecond is > 0 and var f ? f : 30;
        var target = Player.Position + TimeSpan.FromSeconds(frames / fps);
        Player.Position = target < TimeSpan.Zero ? TimeSpan.Zero : target;
        SyncFromPlayer();
    }

    private void TogglePlay()
    {
        if (_playing)
        {
            Player.Pause();
        }
        else
        {
            Player.Play();
        }

        SetPlaying(!_playing);
    }

    private void SetPlaying(bool playing)
    {
        _playing = playing;
        PlayButton.Content = playing ? "Pause" : "Play";
    }

    private void SyncFromPlayer()
    {
        if (_vm is null || !_vm.HasVideo)
        {
            return;
        }

        _vm.Playhead = Player.Position;
        _updatingSlider = true;
        Seek.Value = Player.Position.TotalSeconds;
        _updatingSlider = false;
    }

    private void DrawSegments()
    {
        SegmentsCanvas.Children.Clear();
        if (_vm?.Timeline is not { } timeline || SegmentsCanvas.ActualWidth <= 0)
        {
            return;
        }

        double total = timeline.SourceDuration.TotalSeconds;
        var brush = (Brush)FindResource("AccentBrush");
        foreach (var s in timeline.Segments)
        {
            var rect = new Rectangle
            {
                Width = Math.Max(1, SegmentsCanvas.ActualWidth * s.Duration.TotalSeconds / total),
                Height = SegmentsCanvas.ActualHeight,
                Fill = brush,
            };
            Canvas.SetLeft(rect, SegmentsCanvas.ActualWidth * s.Start.TotalSeconds / total);
            SegmentsCanvas.Children.Add(rect);
        }
    }
}
