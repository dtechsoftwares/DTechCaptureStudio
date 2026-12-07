using System.Runtime.InteropServices;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.Capture.Discovery;

/// <summary>Enumerates displays with EnumDisplayMonitors. The process is per-monitor DPI aware, so all values are physical pixels.</summary>
public sealed unsafe class MonitorService : IMonitorService
{
    /// <inheritdoc />
    public IReadOnlyList<DisplayMonitor> GetMonitors()
    {
        var handles = new List<nint>();
        var gc = GCHandle.Alloc(handles);
        try
        {
            Win32.EnumDisplayMonitors(0, 0, &CollectMonitor, GCHandle.ToIntPtr(gc));
        }
        finally
        {
            gc.Free();
        }

        var monitors = new List<DisplayMonitor>(handles.Count);
        foreach (nint handle in handles)
        {
            var monitor = Describe(handle);
            if (monitor is not null)
            {
                monitors.Add(monitor);
            }
        }

        // Primary first, then left to right, then top to bottom; name them in that order.
        var ordered = monitors
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.Bounds.X)
            .ThenBy(m => m.Bounds.Y)
            .ToList();

        for (int i = 0; i < ordered.Count; i++)
        {
            string name = ordered[i].IsPrimary ? $"Display {i + 1} (Primary)" : $"Display {i + 1}";
            ordered[i] = ordered[i] with { FriendlyName = name };
        }

        return ordered;
    }

    /// <inheritdoc />
    public ScreenRect GetVirtualDesktopBounds() => new(
        Win32.GetSystemMetrics(Win32.SM_XVIRTUALSCREEN),
        Win32.GetSystemMetrics(Win32.SM_YVIRTUALSCREEN),
        Win32.GetSystemMetrics(Win32.SM_CXVIRTUALSCREEN),
        Win32.GetSystemMetrics(Win32.SM_CYVIRTUALSCREEN));

    private static DisplayMonitor? Describe(nint handle)
    {
        var info = new MONITORINFOEXW { cbSize = sizeof(MONITORINFOEXW) };
        if (!Win32.GetMonitorInfo(handle, &info))
        {
            return null;
        }

        string device = new string(info.szDevice).TrimEnd('\0');

        int refresh = 0;
        var rotation = DisplayRotation.None;
        var mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        if (Win32.EnumDisplaySettings(device, Win32.ENUM_CURRENT_SETTINGS, &mode))
        {
            // 0 and 1 mean "hardware default"; treat them as unknown.
            refresh = mode.dmDisplayFrequency > 1 ? (int)mode.dmDisplayFrequency : 0;
            rotation = mode.dmDisplayOrientation switch
            {
                1 => DisplayRotation.Rotate90,
                2 => DisplayRotation.Rotate180,
                3 => DisplayRotation.Rotate270,
                _ => DisplayRotation.None,
            };
        }

        double scale = Win32.GetDpiForMonitor(handle, Win32.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0
            ? dpiX / 96.0
            : 1.0;

        return new DisplayMonitor(
            device,
            handle,
            device,
            ToRect(info.rcMonitor),
            ToRect(info.rcWork),
            (info.dwFlags & Win32.MONITORINFOF_PRIMARY) != 0,
            refresh,
            scale,
            rotation);
    }

    private static ScreenRect ToRect(RECT r) => ScreenRect.FromEdges(r.Left, r.Top, r.Right, r.Bottom);

    [UnmanagedCallersOnly]
    private static int CollectMonitor(nint monitor, nint hdc, RECT* rect, nint data)
    {
        var list = (List<nint>)GCHandle.FromIntPtr(data).Target!;
        list.Add(monitor);
        return 1;
    }
}
