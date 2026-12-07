using System.ComponentModel;
using System.Runtime.InteropServices;
using DTechCaptureStudio.Core.Capture;

namespace DTechCaptureStudio.Platform.Windows.Interop;

/// <summary>Window operations the UI needs in physical pixels, independent of WPF's DPI scaling.</summary>
public static class WindowHelper
{
    private const nint HwndTopmost = -1;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;

    /// <summary>Moves and sizes a window to <paramref name="bounds"/> in physical desktop pixels, keeping it topmost.</summary>
    public static void SetBoundsTopmost(nint hwnd, ScreenRect bounds)
    {
        if (!Win32.SetWindowPos(hwnd, HwndTopmost, bounds.X, bounds.Y, bounds.Width, bounds.Height, SwpNoActivate | SwpShowWindow))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>
    /// Keeps a window out of every screen capture, including ours, so overlays never appear in recordings.
    /// Returns false on Windows builds that do not support exclusion.
    /// </summary>
    public static bool TryExcludeFromCapture(nint hwnd) => Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
}
