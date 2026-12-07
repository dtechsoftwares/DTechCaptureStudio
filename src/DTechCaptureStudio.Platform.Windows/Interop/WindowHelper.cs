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

    private const int GwlExStyle = -20;
    private const nint WsExTransparent = 0x20;
    private const nint WsExToolWindow = 0x80;
    private const nint WsExLayered = 0x80000;
    private const nint WsExNoActivate = 0x8000000;
    private const uint ModNoRepeat = 0x4000;

    /// <summary>Makes a window ignore the mouse (clicks fall through), stay out of Alt+Tab and never take focus.</summary>
    public static void MakeClickThrough(nint hwnd)
    {
        nint style = Win32.GetWindowLongPtr(hwnd, GwlExStyle);
        Win32.SetWindowLongPtr(hwnd, GwlExStyle, style | WsExTransparent | WsExLayered | WsExToolWindow | WsExNoActivate);
    }

    /// <summary>Registers a system-wide hotkey. Returns false when another program already uses it.</summary>
    public static bool RegisterHotKey(nint hwnd, int id, int modifiers, int virtualKey) =>
        Win32.RegisterHotKey(hwnd, id, (uint)modifiers | ModNoRepeat, (uint)virtualKey);

    public static void UnregisterHotKey(nint hwnd, int id) => Win32.UnregisterHotKey(hwnd, id);

    /// <summary>Mouse position in physical desktop pixels.</summary>
    public static (int X, int Y) GetCursorPosition() => Win32.GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    /// <summary>True while the left or right mouse button is held.</summary>
    public static (bool Left, bool Right) GetMouseButtons() =>
        ((Win32.GetAsyncKeyState(0x01) & 0x8000) != 0, (Win32.GetAsyncKeyState(0x02) & 0x8000) != 0);
}
