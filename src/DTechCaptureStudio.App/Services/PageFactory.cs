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
        PageKey.Updates => _services.GetRequiredService<UpdatesViewModel>(),
        PageKey.About => _services.GetRequiredService<AboutViewModel>(),
        PageKey.RecordScreen => CreateCapturePage(CaptureMode.Screen),
        PageKey.RecordWindow => CreateCapturePage(CaptureMode.Window),
        PageKey.RecordRegion => CreateCapturePage(CaptureMode.Region),
        PageKey.Webcam => _services.GetRequiredService<WebcamViewModel>(),
        PageKey.Screenshots => _services.GetRequiredService<ScreenshotsViewModel>(),
        PageKey.Library => _services.GetRequiredService<LibraryViewModel>(),
        PageKey.Editor => _services.GetRequiredService<EditorViewModel>(),
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown page."),
    };

    private CaptureViewModel CreateCapturePage(CaptureMode mode) =>
        ActivatorUtilities.CreateInstance<CaptureViewModel>(_services, mode);
}
