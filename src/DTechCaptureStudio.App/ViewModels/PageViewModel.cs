using CommunityToolkit.Mvvm.ComponentModel;

namespace DTechCaptureStudio.App.ViewModels;

/// <summary>Base class for pages shown in the main content area.</summary>
public abstract class PageViewModel : ObservableObject
{
    /// <summary>Page heading.</summary>
    public abstract string Title { get; }

    /// <summary>Called every time the page becomes visible.</summary>
    public virtual void OnNavigatedTo()
    {
    }

    /// <summary>Called when another page replaces this one.</summary>
    public virtual void OnNavigatedFrom()
    {
    }
}
