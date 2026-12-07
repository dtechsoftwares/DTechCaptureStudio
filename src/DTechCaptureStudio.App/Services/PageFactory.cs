using DTechCaptureStudio.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DTechCaptureStudio.App.Services;

/// <summary>Creates the view model for each page. Pages whose engine is not built yet describe their phase.</summary>
public sealed class PageFactory
{
    private readonly IServiceProvider _services;

    public PageFactory(IServiceProvider services) => _services = services;

    /// <summary>Creates the page for <paramref name="key"/>.</summary>
    public PageViewModel Create(PageKey key) => key switch
    {
        PageKey.Home => _services.GetRequiredService<HomeViewModel>(),
        PageKey.Settings => _services.GetRequiredService<SettingsViewModel>(),
        PageKey.About => _services.GetRequiredService<AboutViewModel>(),
        PageKey.RecordScreen => CreateCapturePage(CaptureMode.Screen),
        PageKey.RecordWindow => CreateCapturePage(CaptureMode.Window),
        PageKey.RecordRegion => CreateCapturePage(CaptureMode.Region),
        PageKey.Webcam => new PlannedFeatureViewModel(
            "Webcam", "", 5,
            "Add your camera to recordings, or record the camera on its own.",
            [
                "Camera selection and live preview",
                "Picture-in-picture overlay with circular or rectangular frames",
                "Resizable and movable overlay",
            ]),
        PageKey.Screenshots => new PlannedFeatureViewModel(
            "Screenshots", "", 5,
            "Capture full-resolution screenshots of a monitor, window or region.",
            [
                "Full screen, monitor, window and region screenshots",
                "Delayed capture and custom shortcuts",
                "PNG, JPEG, BMP and WebP output",
            ]),
        PageKey.Library => new PlannedFeatureViewModel(
            "Recordings Library", "", 6,
            "Browse, search and manage everything you have recorded.",
            [
                "Thumbnails, duration, resolution, frame rate and size for every recording",
                "Search, filter by date, resolution or duration, and sort",
                "Rename, delete, play, export, or open in the editor",
                "Nothing is ever deleted without your permission",
            ]),
        PageKey.Editor => new PlannedFeatureViewModel(
            "Video Editor", "", 7,
            "Trim and polish recordings without leaving the app.",
            [
                "Timeline with frame-accurate navigation",
                "Trim without re-encoding where the file allows it",
                "Crop, audio volume and mute, resolution conversion",
                "Export presets with real progress",
            ]),
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown page."),
    };

    private CaptureViewModel CreateCapturePage(CaptureMode mode) =>
        ActivatorUtilities.CreateInstance<CaptureViewModel>(_services, mode);
}
