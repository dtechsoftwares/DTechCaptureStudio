namespace DTechCaptureStudio.Core.Capture;

/// <summary>Rules for user-drawn capture regions.</summary>
public static class RegionMath
{
    /// <summary>Smallest region the recorder accepts, in pixels per side.</summary>
    public const int MinimumSize = 64;

    /// <summary>
    /// Converts a region drawn on the virtual desktop into a region relative to the monitor at <paramref name="monitorBounds"/>,
    /// clipped to that monitor, at least <see cref="MinimumSize"/> pixels per side and with even
    /// dimensions as video encoders require. Returns null when too little of the region lies on the monitor.
    /// </summary>
    public static ScreenRect? NormalizeForMonitor(ScreenRect desktopRegion, ScreenRect monitorBounds)
    {
        var clipped = desktopRegion.Intersect(monitorBounds);
        if (clipped.IsEmpty)
        {
            return null;
        }

        int width = clipped.Width & ~1;
        int height = clipped.Height & ~1;
        if (width < MinimumSize || height < MinimumSize)
        {
            return null;
        }

        return new ScreenRect(clipped.X - monitorBounds.X, clipped.Y - monitorBounds.Y, width, height);
    }

    /// <summary>
    /// Picks the monitor that contains the largest part of <paramref name="desktopRegion"/>, so a region drawn
    /// across two displays is assigned to the one most of it is on.
    /// </summary>
    public static DisplayMonitor? FindBestMonitor(ScreenRect desktopRegion, IEnumerable<DisplayMonitor> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        DisplayMonitor? best = null;
        long bestArea = 0;
        foreach (var monitor in monitors)
        {
            var overlap = desktopRegion.Intersect(monitor.Bounds);
            long area = (long)overlap.Width * overlap.Height;
            if (area > bestArea)
            {
                best = monitor;
                bestArea = area;
            }
        }

        return best;
    }

    /// <summary>
    /// Places a preset-sized region (for example 1280x720) centred on <paramref name="monitorBounds"/>,
    /// shrinking it to fit when the monitor is smaller. The result is relative to the monitor.
    /// </summary>
    public static ScreenRect CenterPreset(Recording.Resolution size, ScreenRect monitorBounds)
    {
        int width = Math.Min(size.Width, monitorBounds.Width) & ~1;
        int height = Math.Min(size.Height, monitorBounds.Height) & ~1;
        return new ScreenRect((monitorBounds.Width - width) / 2, (monitorBounds.Height - height) / 2, width, height);
    }
}
