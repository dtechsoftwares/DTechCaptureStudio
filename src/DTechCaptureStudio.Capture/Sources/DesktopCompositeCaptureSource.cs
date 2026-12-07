using DTechCaptureStudio.Capture.Gpu;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace DTechCaptureStudio.Capture.Sources;

/// <summary>
/// Captures the whole virtual desktop by running one capture per monitor and placing each monitor's
/// latest image at its desktop position in one GPU texture. Areas no monitor covers stay black.
/// </summary>
public sealed partial class DesktopCompositeCaptureSource : CaptureSourceBase
{
    private readonly GraphicsDevice _graphics;
    private readonly Func<CaptureTarget, ICaptureSource> _createChild;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();
    private readonly List<(ICaptureSource Source, ScreenRect Bounds)> _children = [];
    private readonly Dictionary<ICaptureSource, VideoFrame> _latest = [];
    private readonly List<Task> _pumps = [];

    private TexturePool? _pool;
    private ScreenRect _desktop;

    public DesktopCompositeCaptureSource(
        GraphicsDevice graphics, DesktopCaptureTarget target, CaptureOptions options,
        Func<CaptureTarget, ICaptureSource> createChild, ILogger logger)
        : base(target, CaptureBackend.WindowsGraphicsCapture, options)
    {
        _graphics = graphics;
        _createChild = createChild;
        _logger = logger;
    }

    /// <inheritdoc />
    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        var monitors = ((DesktopCaptureTarget)Target).Monitors;
        if (monitors.Count == 0)
        {
            throw new InvalidOperationException("No monitors to capture.");
        }

        _desktop = monitors.Select(m => m.Bounds).Aggregate((a, b) => a.Union(b));
        FrameSize = new Resolution(_desktop.Width & ~1, _desktop.Height & ~1);
        _pool = new TexturePool(_graphics.Device, FrameSize, Format.B8G8R8A8_UNorm, Options.QueueCapacity + 3);

        foreach (var monitor in monitors)
        {
            var child = _createChild(new MonitorCaptureTarget(monitor));
            child.Ended += OnChildEnded;
            _children.Add((child, monitor.Bounds.Offset(-_desktop.X, -_desktop.Y)));
        }

        foreach (var (child, _) in _children)
        {
            await child.StartAsync(cancellationToken).ConfigureAwait(false);
        }

        MarkStarted();
        foreach (var (child, bounds) in _children)
        {
            _pumps.Add(Task.Run(() => PumpAsync(child, bounds), CancellationToken.None));
        }

        LogStarted(_children.Count, FrameSize);
    }

    /// <inheritdoc />
    protected override void StopNative()
    {
        foreach (var (child, _) in _children)
        {
            child.Ended -= OnChildEnded;
            _ = child.StopAsync();
        }
    }

    /// <inheritdoc />
    protected override async ValueTask ReleaseResourcesAsync()
    {
        await Task.WhenAll(_pumps).ConfigureAwait(false);
        foreach (var (child, _) in _children)
        {
            await child.DisposeAsync().ConfigureAwait(false);
        }

        lock (_gate)
        {
            foreach (var frame in _latest.Values)
            {
                frame.Dispose();
            }

            _latest.Clear();
            _pool?.Dispose();
        }
    }

    private async Task PumpAsync(ICaptureSource child, ScreenRect bounds)
    {
        try
        {
            await foreach (var frame in child.Frames.ReadAllAsync().ConfigureAwait(false))
            {
                Compose(child, frame, bounds);
            }
        }
        catch (Exception ex) when (ex is SharpGenException or InvalidOperationException)
        {
            LogComposeFailed(ex);
            End(_graphics.RecoverIfLost() ? CaptureEndReason.DeviceLost : CaptureEndReason.Failed, ex);
        }
    }

    private void Compose(ICaptureSource child, VideoFrame frame, ScreenRect bounds)
    {
        lock (_gate)
        {
            if (!IsRunning || _pool is null)
            {
                frame.Dispose();
                return;
            }

            if (_latest.Remove(child, out var previous))
            {
                previous.Dispose();
            }

            _latest[child] = frame;

            var parts = _children
                .Where(c => _latest.ContainsKey(c.Source))
                .Select(c => (Frame: _latest[c.Source], c.Bounds))
                .ToList();

            Publish(_pool.CreateFrame(frame.Timestamp, destination =>
            {
                using var scope = _graphics.EnterContext();
                foreach (var (part, target) in parts)
                {
                    // The frame owns the texture; take our own reference for the wrapper's lifetime.
                    using var source = new ID3D11Texture2D(part.NativeTexture);
                    source.AddRef();
                    int width = Math.Min(part.Size.Width, Math.Min(target.Width, FrameSize.Width - target.X));
                    int height = Math.Min(part.Size.Height, Math.Min(target.Height, FrameSize.Height - target.Y));
                    if (width > 0 && height > 0)
                    {
                        _graphics.Context.CopySubresourceRegion(destination, 0, (uint)target.X, (uint)target.Y, 0, source, 0, new Box(0, 0, 0, width, height, 1));
                    }
                }
            }));
        }
    }

    private void OnChildEnded(object? sender, CaptureEndedEventArgs e)
    {
        if (e.Reason != CaptureEndReason.Stopped)
        {
            End(e.Reason, e.Error);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Desktop capture started: {MonitorCount} monitors, {Size}")]
    private partial void LogStarted(int monitorCount, Resolution size);

    [LoggerMessage(Level = LogLevel.Error, Message = "Composing the desktop frame failed")]
    private partial void LogComposeFailed(Exception exception);
}
