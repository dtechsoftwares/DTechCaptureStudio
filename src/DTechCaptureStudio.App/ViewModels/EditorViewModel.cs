using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DTechCaptureStudio.App.Services;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Editing;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Editor;
using DTechCaptureStudio.Encoding;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>
/// Video editor: preview, mark in and out points, trim or cut, crop, resize, change volume, and export.
/// The original file is never changed; exports go to a new file.
/// </summary>
public sealed partial class EditorViewModel : PageViewModel, IDisposable
{
    private readonly VideoExporter _exporter;
    private readonly LibraryService _library;
    private readonly IDialogService _dialogs;
    private readonly ILogger<EditorViewModel> _logger;
    private CancellationTokenSource? _export;

    public EditorViewModel(VideoExporter exporter, LibraryService library, IDialogService dialogs, ILogger<EditorViewModel> logger)
    {
        _exporter = exporter;
        _library = library;
        _dialogs = dialogs;
        _logger = logger;
        SelectedPreset = ExportPreset.Original;
    }

    /// <summary>Raised when the timeline segments change, so the view can redraw them.</summary>
    public event EventHandler? TimelineChanged;

    /// <summary>Raised when the view should move playback to a source time.</summary>
    public event EventHandler<TimeSpan>? SeekRequested;

    /// <inheritdoc />
    public override string Title => "Video Editor";

    public IReadOnlyList<ExportPreset> Presets { get; } = ExportPreset.All;

    public IReadOnlyList<int> FrameRates { get; } = [24, 25, 30, 50, 60];

    public EditTimeline? Timeline { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVideo), nameof(SourceDescription))]
    [NotifyCanExecuteChangedFor(nameof(MarkInCommand), nameof(MarkOutCommand), nameof(TrimToSelectionCommand), nameof(CutSelectionCommand),
        nameof(ResetCommand), nameof(ExportCommand))]
    public partial VideoFileInfo? Info { get; set; }

    [ObservableProperty]
    public partial string? SourcePath { get; set; }

    [ObservableProperty]
    public partial Uri? PreviewSource { get; set; }

    public bool HasVideo => Info is not null;

    public string SourceDescription => Info is { } i
        ? string.Create(CultureInfo.CurrentCulture, $"{Path.GetFileName(SourcePath)} · {Format(i.Duration)} · {i.Width} × {i.Height} · {i.FramesPerSecond:0.##} fps · {i.VideoCodec}{(i.AudioCodec is null ? " · no sound" : " + " + i.AudioCodec)}")
        : "Open a video, or choose Edit in the library.";

    /// <summary>Current playback position in the source, kept up to date by the view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayheadText))]
    public partial TimeSpan Playhead { get; set; }

    public string PlayheadText => Format(Playhead);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(TrimToSelectionCommand), nameof(CutSelectionCommand))]
    public partial TimeSpan? InPoint { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(TrimToSelectionCommand), nameof(CutSelectionCommand))]
    public partial TimeSpan? OutPoint { get; set; }

    public string SelectionText => (InPoint, OutPoint) switch
    {
        ({ } a, { } b) => $"Selection {Format(a)} to {Format(b)} ({Format(b - a)})",
        ({ } a, null) => $"In point {Format(a)}; now mark the out point",
        (null, { } b) => $"Out point {Format(b)}; now mark the in point",
        _ => "Play or drag to a moment, then mark in and out points.",
    };

    [ObservableProperty]
    public partial string OutputDurationText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ExportPreset SelectedPreset { get; set; }

    [ObservableProperty]
    public partial int FramesPerSecond { get; set; } = 30;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStreamCopy))]
    public partial bool CropEnabled { get; set; }

    [ObservableProperty]
    public partial int CropX { get; set; }

    [ObservableProperty]
    public partial int CropY { get; set; }

    [ObservableProperty]
    public partial int CropWidth { get; set; }

    [ObservableProperty]
    public partial int CropHeight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStreamCopy))]
    public partial double VolumePercent { get; set; } = 100;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStreamCopy))]
    public partial bool RemoveAudio { get; set; }

    [ObservableProperty]
    public partial bool FastExport { get; set; }

    /// <summary>True when the edit only cuts time and the "Same as the recording" preset is chosen.</summary>
    public bool CanStreamCopy => Info is { VideoCodec: "H.264" or "HEVC" } && !CropEnabled && !RemoveAudio
                                 && Math.Abs(VolumePercent - 100) < 0.5 && SelectedPreset == ExportPreset.Original;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(CancelExportCommand), nameof(OpenCommand))]
    public partial bool IsExporting { get; set; }

    [ObservableProperty]
    public partial double ExportPercent { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Open a video to start editing. The original file is never changed.";

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowExportCommand))]
    public partial string? LastExportPath { get; set; }

    public override void OnNavigatedTo()
    {
        if (EditorRequest.Path is { } path)
        {
            EditorRequest.Path = null;
            Load(path);
        }
    }

    partial void OnSelectedPresetChanged(ExportPreset value)
    {
        if (value.FramesPerSecond is { } fps)
        {
            FramesPerSecond = fps;
        }
        else if (Info is { } info)
        {
            FramesPerSecond = SourceFps(info);
        }

        OnPropertyChanged(nameof(CanStreamCopy));
    }

    private bool CanOpen() => !IsExporting;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open()
    {
        string? file = _dialogs.PickVideoFile(SourcePath is null ? _library.RecordingsFolder : Path.GetDirectoryName(SourcePath));
        if (file is not null)
        {
            Load(file);
        }
    }

    private bool HasVideoLoaded() => Info is not null && !IsExporting;

    [RelayCommand(CanExecute = nameof(HasVideoLoaded))]
    private void MarkIn() => InPoint = Playhead;

    [RelayCommand(CanExecute = nameof(HasVideoLoaded))]
    private void MarkOut() => OutPoint = Playhead;

    private bool HasSelection() => HasVideoLoaded() && InPoint is { } a && OutPoint is { } b && b > a;

    /// <summary>Keeps only the selection.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void TrimToSelection()
    {
        var timeline = Timeline!;
        if (!timeline.TrimStart(InPoint!.Value) || !timeline.TrimEnd(OutPoint!.Value))
        {
            ShowWarning("That would leave nothing to export.");
            return;
        }

        AfterEdit($"Kept {Format(OutPoint.Value - InPoint.Value)} between the in and out points.");
    }

    /// <summary>Removes the selection and joins what is either side.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void CutSelection()
    {
        if (!Timeline!.Cut(new TimeRange(InPoint!.Value, OutPoint!.Value)))
        {
            ShowWarning("That would leave nothing to export.");
            return;
        }

        AfterEdit($"Cut out {Format(OutPoint.Value - InPoint.Value)}.");
    }

    [RelayCommand(CanExecute = nameof(HasVideoLoaded))]
    private void Reset()
    {
        Timeline!.Reset();
        CropEnabled = false;
        VolumePercent = 100;
        RemoveAudio = false;
        AfterEdit("All edits undone.");
    }

    [RelayCommand]
    private void JumpTo(string which)
    {
        if (Timeline is null)
        {
            return;
        }

        var target = which switch
        {
            "in" => InPoint ?? TimeSpan.Zero,
            "out" => OutPoint ?? Timeline.SourceDuration,
            _ => TimeSpan.Zero,
        };
        SeekRequested?.Invoke(this, target);
    }

    [RelayCommand(CanExecute = nameof(HasVideoLoaded))]
    private async Task ExportAsync()
    {
        var info = Info!;
        var plan = BuildPlan(info, out string? problem);
        if (plan is null)
        {
            ShowWarning(problem!);
            return;
        }

        string? output = _dialogs.PickSaveVideo(SuggestOutputPath());
        if (output is null)
        {
            return;
        }

        plan = plan with { OutputPath = output };
        var issues = plan.Validate(info.Width, info.Height);
        if (issues.Count > 0)
        {
            ShowWarning(string.Join(" ", issues));
            return;
        }

        IsExporting = true;
        HasError = false;
        ExportPercent = 0;
        _export = new CancellationTokenSource();
        var progress = new Progress<ExportProgress>(p =>
        {
            ExportPercent = p.Fraction * 100;
            Status = string.Create(CultureInfo.CurrentCulture, $"Exporting… {p.Fraction:P0} ({Format(p.Done)} of {Format(p.Total)})");
        });
        try
        {
            bool copy = FastExport && CanStreamCopy;
            var result = await _exporter.ExportAsync(plan, copy, progress, _export.Token).ConfigureAwait(true);
            LastExportPath = result.OutputPath;
            ExportPercent = 100;
            try
            {
                await _library.AddFileAsync(result.OutputPath).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or Microsoft.Data.Sqlite.SqliteException)
            {
                LogError(ex, "Adding the export to the library failed");
            }

            Status = $"Exported {Path.GetFileName(result.OutputPath)} ({Format(result.Duration)}){(result.StreamCopied ? " without re-encoding" : string.Empty)}. It is also in the library.";
        }
        catch (OperationCanceledException)
        {
            Status = "Export cancelled. No file was left behind.";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException
                                   or NotSupportedException or InvalidOperationException or SharpGen.Runtime.SharpGenException
                                   or System.Runtime.InteropServices.COMException)
        {
            LogError(ex, "Export failed");
            HasError = true;
            Status = $"Export failed: {ex.Message}";
        }
        finally
        {
            _export.Dispose();
            _export = null;
            IsExporting = false;
        }
    }

    private bool CanCancelExport() => IsExporting;

    [RelayCommand(CanExecute = nameof(CanCancelExport))]
    private void CancelExport() => _export?.Cancel();

    public void Dispose()
    {
        _export?.Cancel();
        _export?.Dispose();
    }

    private bool CanShowExport() => LastExportPath is not null && File.Exists(LastExportPath);

    [RelayCommand(CanExecute = nameof(CanShowExport))]
    private void ShowExport() => _dialogs.ShowInFolder(LastExportPath!);

    /// <summary>Builds the plan from the current choices; the output path is filled in later.</summary>
    internal ExportPlan? BuildPlan(VideoFileInfo info, out string? problem)
    {
        problem = null;
        ScreenRect? crop = null;
        if (CropEnabled)
        {
            crop = new ScreenRect(CropX, CropY, CropWidth, CropHeight);
            if (CropX < 0 || CropY < 0 || CropWidth < 16 || CropHeight < 16 || CropX + CropWidth > info.Width || CropY + CropHeight > info.Height)
            {
                problem = $"The crop area must fit inside {info.Width} × {info.Height} and be at least 16 × 16.";
                return null;
            }
        }

        var picture = crop is { } c ? new Resolution(c.Width, c.Height) : new Resolution(info.Width, info.Height);
        var size = ExportPreset.FitSize(picture, SelectedPreset.Size);
        return new ExportPlan(
            SourcePath!, SourcePath! + ".export.mp4", Timeline!.Segments.ToList(), crop, size, FramesPerSecond,
            SelectedPreset.Codec, SelectedPreset.Quality, VolumePercent / 100.0, RemoveAudio);
    }

    private void Load(string path)
    {
        try
        {
            var info = VideoFileReader.Probe(path);
            if (info.Duration <= TimeSpan.Zero)
            {
                throw new InvalidDataException("The video's length is unknown, so it cannot be edited. It may be unfinished or damaged.");
            }

            SourcePath = path;
            Timeline = new EditTimeline(info.Duration);
            Info = info;
            PreviewSource = new Uri(path);
            InPoint = null;
            OutPoint = null;
            CropEnabled = false;
            CropX = 0;
            CropY = 0;
            CropWidth = info.Width;
            CropHeight = info.Height;
            VolumePercent = 100;
            RemoveAudio = info.AudioCodec is null;
            FramesPerSecond = SelectedPreset.FramesPerSecond ?? SourceFps(info);
            LastExportPath = null;
            AfterEdit("Ready. Mark in and out points, then trim or cut. Exports go to a new file.");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or FileNotFoundException or SharpGen.Runtime.SharpGenException
                                   or System.Runtime.InteropServices.COMException)
        {
            LogError(ex, "Opening the video failed");
            HasError = true;
            Status = $"This video cannot be opened: {ex.Message}";
        }
    }

    private string SuggestOutputPath()
    {
        string folder = Path.GetDirectoryName(SourcePath!) ?? _library.RecordingsFolder;
        string stem = Path.GetFileNameWithoutExtension(SourcePath!) + " (edited)";
        string candidate = Path.Combine(folder, stem + ".mp4");
        for (int i = 2; File.Exists(candidate); i++)
        {
            candidate = Path.Combine(folder, $"{stem} {i}.mp4");
        }

        return candidate;
    }

    private void AfterEdit(string message)
    {
        HasError = false;
        Status = message;
        OutputDurationText = Timeline is null ? string.Empty
            : Timeline.IsUnchanged ? $"Export length {Format(Timeline.OutputDuration)} (whole video)"
            : $"Export length {Format(Timeline.OutputDuration)} in {Timeline.Segments.Count} part{(Timeline.Segments.Count == 1 ? string.Empty : "s")}";
        InPoint = null;
        OutPoint = null;
        TimelineChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowWarning(string message)
    {
        HasError = true;
        Status = message;
    }

    private static int SourceFps(VideoFileInfo info) => info.FramesPerSecond is > 0 and <= 240 ? (int)Math.Round(info.FramesPerSecond) : 30;

    private static string Format(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss\.f" : @"m\:ss\.f", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Message}")]
    private partial void LogError(Exception exception, string message);
}
