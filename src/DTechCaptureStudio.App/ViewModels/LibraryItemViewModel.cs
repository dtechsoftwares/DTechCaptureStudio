using System.Globalization;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using DTechCaptureStudio.Core.Library;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>One recording in the library list.</summary>
public sealed partial class LibraryItemViewModel : ObservableObject
{
    public LibraryItemViewModel(RecordingEntry entry) => Entry = entry;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(FileName), nameof(Details), nameof(Created), nameof(Exists), nameof(StatusText))]
    public partial RecordingEntry Entry { get; set; }

    [ObservableProperty]
    public partial BitmapImage? Thumbnail { get; set; }

    public string Title => Entry.Title;

    public string FileName => Path.GetFileName(Entry.FilePath);

    public bool Exists => File.Exists(Entry.FilePath);

    public string Created => Entry.CreatedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string Details => string.Create(CultureInfo.CurrentCulture,
        $"{FormatDuration(Entry.Duration)} · {Entry.Width} × {Entry.Height} · {Entry.FramesPerSecond:0.##} fps · {Entry.VideoCodec}{(Entry.AudioCodec is null ? string.Empty : " + " + Entry.AudioCodec)} · {FormatSize(Entry.SizeBytes)}");

    public string? StatusText => !Exists ? "File missing"
        : Entry.Status switch
        {
            RecordingStatus.Interrupted => "Stopped early",
            RecordingStatus.Failed => "Failed",
            _ => null,
        };

    public static string FormatDuration(TimeSpan d) => d.TotalHours >= 1
        ? d.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : d.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(CultureInfo.CurrentCulture, $"{bytes / (double)(1L << 30):0.00} GB"),
        >= 1L << 20 => string.Create(CultureInfo.CurrentCulture, $"{bytes / (double)(1L << 20):0.0} MB"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024.0:0} KB"),
    };

    /// <summary>Re-reads whether the file exists (after it was moved or deleted outside the app).</summary>
    public void RefreshFileState()
    {
        OnPropertyChanged(nameof(Exists));
        OnPropertyChanged(nameof(StatusText));
    }
}
