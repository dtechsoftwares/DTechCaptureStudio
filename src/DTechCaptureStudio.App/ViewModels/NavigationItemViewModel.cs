using CommunityToolkit.Mvvm.ComponentModel;
using DTechCaptureStudio.App.Services;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>One entry in the sidebar.</summary>
public sealed partial class NavigationItemViewModel : ObservableObject
{
    private readonly INavigationService _navigation;

    public NavigationItemViewModel(PageKey key, string label, string glyph, INavigationService navigation)
    {
        Key = key;
        Label = label;
        Glyph = glyph;
        _navigation = navigation;
    }

    public PageKey Key { get; }

    public string Label { get; }

    /// <summary>Segoe Fluent Icons / MDL2 glyph.</summary>
    public string Glyph { get; }

    /// <summary>True when this item's page is shown. Setting it to true navigates.</summary>
    public bool IsSelected
    {
        get => _navigation.CurrentKey == Key;
        set
        {
            if (value)
            {
                _navigation.NavigateTo(Key);
            }
        }
    }

    /// <summary>Re-reads <see cref="IsSelected"/> after navigation.</summary>
    public void Refresh() => OnPropertyChanged(nameof(IsSelected));
}
