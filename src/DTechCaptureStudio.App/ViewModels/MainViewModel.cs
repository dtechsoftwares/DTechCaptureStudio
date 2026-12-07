using CommunityToolkit.Mvvm.ComponentModel;
using DTechCaptureStudio.App.Services;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>View model of the main window: sidebar and current page.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly INavigationService _navigation;

    public MainViewModel(INavigationService navigation, AppInfo appInfo)
    {
        _navigation = navigation;
        AppInfo = appInfo;

        Items =
        [
            new(PageKey.Home, "Home", "", navigation),
            new(PageKey.RecordScreen, "Record Screen", "", navigation),
            new(PageKey.RecordWindow, "Record Window", "", navigation),
            new(PageKey.RecordRegion, "Record Region", "", navigation),
            new(PageKey.Webcam, "Webcam", "", navigation),
            new(PageKey.Screenshots, "Screenshots", "", navigation),
            new(PageKey.Library, "Recordings Library", "", navigation),
            new(PageKey.Editor, "Video Editor", "", navigation),
        ];

        FooterItems =
        [
            new(PageKey.Settings, "Settings", "", navigation),
            new(PageKey.Updates, "Updates", "", navigation),
            new(PageKey.About, "About", "", navigation),
        ];

        navigation.Navigated += (_, _) =>
        {
            OnPropertyChanged(nameof(CurrentPage));
            foreach (var item in Items.Concat(FooterItems))
            {
                item.Refresh();
            }
        };
    }

    public AppInfo AppInfo { get; }

    /// <summary>Main navigation entries.</summary>
    public IReadOnlyList<NavigationItemViewModel> Items { get; }

    /// <summary>Entries pinned to the bottom of the sidebar.</summary>
    public IReadOnlyList<NavigationItemViewModel> FooterItems { get; }

    /// <summary>The page shown in the content area.</summary>
    public PageViewModel? CurrentPage => _navigation.CurrentPage;

    /// <summary>Shows the start page.</summary>
    public void Initialize() => _navigation.NavigateTo(PageKey.Home);
}
