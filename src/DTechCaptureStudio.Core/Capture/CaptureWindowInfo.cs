namespace DTechCaptureStudio.Core.Capture;

/// <summary>A top-level window that can be captured.</summary>
/// <param name="Handle">Native HWND.</param>
/// <param name="Title">Window title.</param>
/// <param name="ProcessName">Executable name without extension.</param>
/// <param name="ProcessId">Owning process id.</param>
/// <param name="Bounds">Visible bounds in physical pixels, excluding the invisible resize border.</param>
/// <param name="IsMinimized">True when minimized; minimized windows deliver no new frames.</param>
public sealed record CaptureWindowInfo(nint Handle, string Title, string ProcessName, int ProcessId, ScreenRect Bounds, bool IsMinimized)
{
    /// <summary>Text for window pickers.</summary>
    public string Description => string.IsNullOrEmpty(ProcessName) ? Title : $"{Title} — {ProcessName}";
}

/// <summary>Lists windows that are worth offering for capture.</summary>
public interface IWindowEnumerationService
{
    /// <summary>
    /// Returns visible, titled, non-tool top-level windows that are not cloaked (for example on another
    /// virtual desktop) and do not belong to this application.
    /// </summary>
    IReadOnlyList<CaptureWindowInfo> GetCapturableWindows();
}
