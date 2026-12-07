namespace DTechCaptureStudio.Core.Capture;

/// <summary>Rotation of a display relative to its native orientation.</summary>
public enum DisplayRotation
{
    None = 0,
    Rotate90 = 90,
    Rotate180 = 180,
    Rotate270 = 270,
}

/// <summary>A connected display as Windows reports it.</summary>
/// <param name="Id">Stable identifier for this session (the GDI device name, e.g. \\.\DISPLAY1).</param>
/// <param name="Handle">Native HMONITOR, valid until the display configuration changes.</param>
/// <param name="FriendlyName">Name for the UI, e.g. "Display 1 (Primary)".</param>
/// <param name="Bounds">Position and size on the virtual desktop in physical pixels.</param>
/// <param name="WorkArea">Bounds minus the taskbar.</param>
/// <param name="IsPrimary">True for the primary display.</param>
/// <param name="RefreshRateHz">Current refresh rate, or 0 when unknown.</param>
/// <param name="DpiScale">Scale factor (1.0 = 96 DPI).</param>
/// <param name="Rotation">Current rotation.</param>
public sealed record DisplayMonitor(
    string Id,
    nint Handle,
    string FriendlyName,
    ScreenRect Bounds,
    ScreenRect WorkArea,
    bool IsPrimary,
    int RefreshRateHz,
    double DpiScale,
    DisplayRotation Rotation)
{
    /// <summary>Native resolution of the display in pixels.</summary>
    public Recording.Resolution Resolution => new(Bounds.Width, Bounds.Height);

    /// <summary>Text for monitor pickers, e.g. "Display 1 (Primary) · 2560x1440 · 144 Hz".</summary>
    public string Description => RefreshRateHz > 0
        ? $"{FriendlyName} · {Bounds.Width}x{Bounds.Height} · {RefreshRateHz} Hz"
        : $"{FriendlyName} · {Bounds.Width}x{Bounds.Height}";
}

/// <summary>Lists connected displays.</summary>
public interface IMonitorService
{
    /// <summary>Returns the connected displays, primary first, then left to right.</summary>
    IReadOnlyList<DisplayMonitor> GetMonitors();

    /// <summary>Bounds of the whole virtual desktop (all monitors).</summary>
    ScreenRect GetVirtualDesktopBounds();
}
