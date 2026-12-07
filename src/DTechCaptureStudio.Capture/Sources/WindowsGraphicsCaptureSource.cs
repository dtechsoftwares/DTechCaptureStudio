using System.Runtime.InteropServices;
using DTechCaptureStudio.Capture.Gpu;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using DTechCaptureStudio.Platform.Windows.Interop;
using Microsoft.Extensions.Logging;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.Mathematics;
using Windows.Foundation.Metadata;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

namespace DTechCaptureStudio.Capture.Sources;

/// <summary>
/// Captures a monitor, a region of a monitor, or a window with Windows.Graphics.Capture. Frames are
/// copied on the GPU into pooled textures (cropped for regions) and queued; nothing touches system memory.
/// </summary>
public sealed partial class WindowsGraphicsCaptureSource : CaptureSourceBase
{
    private const int FramePoolBuffers = 2;

    private readonly GraphicsDevice _graphics;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();

    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _framePool;
    private GraphicsCaptureSession? _session;
    private TexturePool? _texturePool;
    private Windows.Graphics.SizeInt32 _contentSize;
    private ScreenRect? _crop;

    public WindowsGraphicsCaptureSource(GraphicsDevice graphics, CaptureTarget target, CaptureOptions options, ILogger logger)
        : base(target, CaptureBackend.WindowsGraphicsCapture, options)
    {
        if (target is DesktopCaptureTarget)
        {
            throw new ArgumentException("Use DesktopCompositeCaptureSource for desktop capture.", nameof(target));
        }

        _graphics = graphics;
        _logger = logger;
    }

    /// <summary>True when the borderless capture option can be honoured on this Windows build.</summary>
    [System.Runtime.Versioning.SupportedOSPlatformGuard("windows10.0.20348.0")]
    public static bool IsBorderToggleSupported =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)
        && ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired");

    /// <inheritdoc />
    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new NotSupportedException("Windows Graphics Capture is not supported on this system.");
        }

        if (!Options.ShowCaptureBorder && IsBorderToggleSupported)
        {
            await RequestBorderlessAccessAsync().ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _item = Target switch
            {
                WindowCaptureTarget w => WinRtCaptureInterop.CreateItemForWindow(w.Window.Handle),
                MonitorCaptureTarget m => WinRtCaptureInterop.CreateItemForMonitor(m.Monitor.Handle),
                RegionCaptureTarget r => WinRtCaptureInterop.CreateItemForMonitor(r.Monitor.Handle),
                _ => throw new NotSupportedException($"Unsupported target {Target.GetType().Name}."),
            };

            _contentSize = _item.Size;
            _crop = Target is RegionCaptureTarget region ? ClampCrop(region.Region, _contentSize) : null;
            FrameSize = _crop is { } crop ? new Resolution(crop.Width, crop.Height) : new Resolution(_contentSize.Width, _contentSize.Height);
            _texturePool = new TexturePool(_graphics.Device, FrameSize, Vortice.DXGI.Format.B8G8R8A8_UNorm, Options.QueueCapacity + 3);

            _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                _graphics.WinRtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, FramePoolBuffers, _contentSize);
            _framePool.FrameArrived += OnFrameArrived;
            _item.Closed += OnItemClosed;

            _session = _framePool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = Options.CaptureCursor;
            if (IsBorderToggleSupported)
            {
                SetBorder(_session, Options.ShowCaptureBorder);
            }

            _session.StartCapture();
            MarkStarted();
        }

        LogStarted(Target.ModeName, FrameSize);
    }

    /// <inheritdoc />
    protected override void StopNative()
    {
        lock (_gate)
        {
            if (_framePool is not null)
            {
                _framePool.FrameArrived -= OnFrameArrived;
            }

            if (_item is not null)
            {
                _item.Closed -= OnItemClosed;
            }

            _session?.Dispose();
            _framePool?.Dispose();
            _texturePool?.Dispose();
            _session = null;
            _framePool = null;
            _texturePool = null;
            _item = null;
        }
    }

    private static ScreenRect ClampCrop(ScreenRect region, Windows.Graphics.SizeInt32 content)
    {
        var clamped = region.Intersect(new ScreenRect(0, 0, content.Width, content.Height));
        if (clamped.IsEmpty)
        {
            throw new ArgumentException($"Region {region} lies outside the monitor.");
        }

        return clamped with { Width = clamped.Width & ~1, Height = clamped.Height & ~1 };
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.20348.0")]
    private static void SetBorder(GraphicsCaptureSession session, bool required) => session.IsBorderRequired = required;

    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.20348.0")]
    private async Task RequestBorderlessAccessAsync()
    {
        try
        {
            var status = await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless);
            LogBorderlessAccess(status);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            // Without permission the yellow border stays; capture itself is unaffected.
            LogBorderlessFailed(ex);
        }
    }

    private void OnItemClosed(GraphicsCaptureItem sender, object args)
    {
        LogTargetClosed(Target.ModeName);
        End(CaptureEndReason.TargetClosed);
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        try
        {
            using var frame = sender.TryGetNextFrame();
            if (frame is null || !IsRunning)
            {
                return;
            }

            long timestamp = frame.SystemRelativeTime.Ticks;
            var size = frame.ContentSize;

            lock (_gate)
            {
                if (_framePool is null || _texturePool is null)
                {
                    return;
                }

                // A window was resized: rebuild the pools at the new size. Encoders scale to a fixed output later.
                if (Target is WindowCaptureTarget && (size.Width != _contentSize.Width || size.Height != _contentSize.Height)
                    && size.Width > 0 && size.Height > 0)
                {
                    _contentSize = size;
                    _framePool.Recreate(_graphics.WinRtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, FramePoolBuffers, size);
                    _texturePool.Dispose();
                    FrameSize = new Resolution(size.Width & ~1, size.Height & ~1);
                    _texturePool = new TexturePool(_graphics.Device, FrameSize, Vortice.DXGI.Format.B8G8R8A8_UNorm, Options.QueueCapacity + 3);
                    LogResized(FrameSize);
                    return;
                }

                using var source = new ID3D11Texture2D(WinRtCaptureInterop.GetTexturePointer(frame.Surface));
                var crop = _crop;
                var output = FrameSize;
                Publish(_texturePool.CreateFrame(timestamp, destination =>
                {
                    using var scope = _graphics.EnterContext();
                    var box = crop is { } c
                        ? new Box(c.X, c.Y, 0, c.Right, c.Bottom, 1)
                        : new Box(0, 0, 0, Math.Min(output.Width, size.Width), Math.Min(output.Height, size.Height), 1);
                    _graphics.Context.CopySubresourceRegion(destination, 0, 0, 0, 0, source, 0, box);
                }));
            }
        }
        catch (Exception ex) when (ex is SharpGenException or COMException)
        {
            bool lost = _graphics.RecoverIfLost();
            LogFrameFailed(ex);
            End(lost ? CaptureEndReason.DeviceLost : CaptureEndReason.Failed, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Windows Graphics Capture started: {Mode}, {Size}")]
    private partial void LogStarted(string mode, Resolution size);

    [LoggerMessage(Level = LogLevel.Information, Message = "Captured window resized to {Size}")]
    private partial void LogResized(Resolution size);

    [LoggerMessage(Level = LogLevel.Information, Message = "Capture target closed ({Mode})")]
    private partial void LogTargetClosed(string mode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Borderless capture access: {Status}")]
    private partial void LogBorderlessAccess(Windows.Security.Authorization.AppCapabilityAccess.AppCapabilityAccessStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Borderless capture access request failed")]
    private partial void LogBorderlessFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Processing a captured frame failed")]
    private partial void LogFrameFailed(Exception exception);
}
