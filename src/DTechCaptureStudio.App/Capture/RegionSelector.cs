using DTechCaptureStudio.Core.Capture;

namespace DTechCaptureStudio.App.Capture;

/// <summary>Lets the user draw a capture region on a monitor.</summary>
public interface IRegionSelector
{
    /// <summary>Shows the overlay; returns the region relative to the monitor, or null if cancelled.</summary>
    ScreenRect? SelectRegion(DisplayMonitor monitor, ScreenRect? initial);
}

/// <inheritdoc />
public sealed class RegionSelector : IRegionSelector
{
    /// <inheritdoc />
    public ScreenRect? SelectRegion(DisplayMonitor monitor, ScreenRect? initial)
    {
        var window = new RegionSelectorWindow(monitor, initial);
        window.ShowDialog();
        return window.Result;
    }
}
