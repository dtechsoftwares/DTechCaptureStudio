using System.Diagnostics;
using System.Runtime.InteropServices;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.Capture.Discovery;

/// <summary>Lists top-level windows the user would recognise in Alt+Tab.</summary>
public sealed unsafe class WindowEnumerationService : IWindowEnumerationService
{
    private readonly int _ownProcessId = Environment.ProcessId;

    /// <inheritdoc />
    public IReadOnlyList<CaptureWindowInfo> GetCapturableWindows()
    {
        var handles = new List<nint>();
        var gc = GCHandle.Alloc(handles);
        try
        {
            Win32.EnumWindows(&CollectWindow, GCHandle.ToIntPtr(gc));
        }
        finally
        {
            gc.Free();
        }

        var processNames = new Dictionary<int, string>();
        var result = new List<CaptureWindowInfo>();
        foreach (nint hwnd in handles)
        {
            var info = TryDescribe(hwnd, processNames);
            if (info is not null)
            {
                result.Add(info);
            }
        }

        return result;
    }

    /// <summary>Returns current information for one window, or null when it can no longer be captured.</summary>
    public static CaptureWindowInfo? Refresh(nint hwnd) =>
        Win32.IsWindow(hwnd) ? TryDescribeCore(hwnd, new Dictionary<int, string>(), ownProcessId: -1) : null;

    private CaptureWindowInfo? TryDescribe(nint hwnd, Dictionary<int, string> processNames) =>
        TryDescribeCore(hwnd, processNames, _ownProcessId);

    private static CaptureWindowInfo? TryDescribeCore(nint hwnd, Dictionary<int, string> processNames, int ownProcessId)
    {
        if (!Win32.IsWindowVisible(hwnd) || Win32.GetWindow(hwnd, Win32.GW_OWNER) != 0)
        {
            return null;
        }

        long exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE);
        if ((exStyle & Win32.WS_EX_TOOLWINDOW) != 0)
        {
            return null;
        }

        // Cloaked windows exist but are not shown (other virtual desktops, suspended UWP apps).
        int cloaked = 0;
        if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, &cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return null;
        }

        int length = Win32.GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return null;
        }

        string title;
        char[] buffer = new char[length + 1];
        fixed (char* p = buffer)
        {
            int copied = Win32.GetWindowText(hwnd, p, buffer.Length);
            title = new string(p, 0, copied);
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if ((int)pid == ownProcessId)
        {
            return null;
        }

        // Extended frame bounds exclude the invisible resize border Windows 10/11 adds around windows.
        RECT bounds;
        if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_EXTENDED_FRAME_BOUNDS, &bounds, sizeof(RECT)) != 0
            && !Win32.GetWindowRect(hwnd, out bounds))
        {
            return null;
        }

        // Tiny windows (tray helpers, hidden toolbars) rarely draw anything, so Windows sends no frames for them
        // and a recording of one has no picture. Region capture uses the same 64x64 minimum.
        bool minimized = Win32.IsIconic(hwnd);
        if (!minimized && (bounds.Right - bounds.Left < MinimumSize || bounds.Bottom - bounds.Top < MinimumSize))
        {
            return null;
        }

        return new CaptureWindowInfo(
            hwnd,
            title,
            GetProcessName((int)pid, processNames),
            (int)pid,
            ScreenRect.FromEdges(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
            Win32.IsIconic(hwnd));
    }

    /// <summary>Smallest window width and height offered for recording.</summary>
    public const int MinimumSize = 64;

    private static string GetProcessName(int pid, Dictionary<int, string> cache)
    {
        if (cache.TryGetValue(pid, out string? name))
        {
            return name;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            name = process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The process exited or is protected; the title is still useful on its own.
            name = string.Empty;
        }

        cache[pid] = name;
        return name;
    }

    [UnmanagedCallersOnly]
    private static int CollectWindow(nint hwnd, nint data)
    {
        var list = (List<nint>)GCHandle.FromIntPtr(data).Target!;
        list.Add(hwnd);
        return 1;
    }
}
