using CommunityToolkit.Mvvm.ComponentModel;
using DTechCaptureStudio.App.ViewModels;

namespace DTechCaptureStudio.App.Services;

/// <summary>Identifies a page in the main navigation.</summary>
public enum PageKey
{
    Home,
    RecordScreen,
    RecordWindow,
    RecordRegion,
    Webcam,
    Screenshots,
    Library,
    Editor,
    Settings,
    Updates,
    About,
}

/// <summary>Switches the page shown in the main window.</summary>
public interface INavigationService
{
    /// <summary>The page currently shown.</summary>
    PageViewModel? CurrentPage { get; }

    /// <summary>Key of the page currently shown.</summary>
    PageKey? CurrentKey { get; }

    /// <summary>Raised after the current page changed.</summary>
    event EventHandler? Navigated;

    /// <summary>Shows the page for <paramref name="key"/>.</summary>
    void NavigateTo(PageKey key);
}

/// <summary>
/// Resolves page view models through a factory so that each page is created on first use and
/// reused afterwards. Pages are notified when they are shown, to refresh live information.
/// </summary>
public sealed partial class NavigationService : ObservableObject, INavigationService
{
    private readonly Func<PageKey, PageViewModel> _pageFactory;
    private readonly Dictionary<PageKey, PageViewModel> _pages = [];

    public NavigationService(Func<PageKey, PageViewModel> pageFactory) => _pageFactory = pageFactory;

    /// <inheritdoc />
    [ObservableProperty]
    public partial PageViewModel? CurrentPage { get; private set; }

    /// <inheritdoc />
    [ObservableProperty]
    public partial PageKey? CurrentKey { get; private set; }

    /// <inheritdoc />
    public event EventHandler? Navigated;

    /// <inheritdoc />
    public void NavigateTo(PageKey key)
    {
        if (CurrentKey == key)
        {
            return;
        }

        if (!_pages.TryGetValue(key, out var page))
        {
            page = _pageFactory(key);
            _pages[key] = page;
        }

        CurrentPage?.OnNavigatedFrom();
        CurrentPage = page;
        CurrentKey = key;
        page.OnNavigatedTo();
        Navigated?.Invoke(this, EventArgs.Empty);
    }
}
