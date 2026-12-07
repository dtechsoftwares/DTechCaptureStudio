namespace DTechCaptureStudio.Core.Capture;

/// <summary>What to capture.</summary>
public abstract record CaptureTarget
{
    /// <summary>Short label used in file names and logs.</summary>
    public abstract string ModeName { get; }
}

/// <summary>An entire monitor.</summary>
public sealed record MonitorCaptureTarget(DisplayMonitor Monitor) : CaptureTarget
{
    /// <inheritdoc />
    public override string ModeName => "Screen";
}

/// <summary>A single application window.</summary>
public sealed record WindowCaptureTarget(CaptureWindowInfo Window) : CaptureTarget
{
    /// <inheritdoc />
    public override string ModeName => "Window";
}

/// <summary>A rectangle on one monitor. <see cref="Region"/> is relative to the monitor's top-left corner.</summary>
public sealed record RegionCaptureTarget(DisplayMonitor Monitor, ScreenRect Region) : CaptureTarget
{
    /// <inheritdoc />
    public override string ModeName => "Region";
}

/// <summary>All monitors composited onto one canvas the size of the virtual desktop.</summary>
public sealed record DesktopCaptureTarget(IReadOnlyList<DisplayMonitor> Monitors) : CaptureTarget
{
    /// <inheritdoc />
    public override string ModeName => "Desktop";
}

/// <summary>The Windows API used to obtain frames.</summary>
public enum CaptureBackend
{
    /// <summary>Pick automatically: Windows Graphics Capture when supported, otherwise Desktop Duplication.</summary>
    Automatic,

    /// <summary>Windows.Graphics.Capture. Required for window capture.</summary>
    WindowsGraphicsCapture,

    /// <summary>DXGI Desktop Duplication. Monitors only.</summary>
    DesktopDuplication,
}
