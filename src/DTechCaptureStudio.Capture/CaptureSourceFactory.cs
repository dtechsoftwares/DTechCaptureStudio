using DTechCaptureStudio.Capture.Sources;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;
using Windows.Graphics.Capture;

namespace DTechCaptureStudio.Capture;

/// <summary>Picks a capture back end and builds the matching source.</summary>
public sealed class CaptureSourceFactory(GraphicsDevice graphics, IMediaClock clock, ILoggerFactory loggerFactory) : ICaptureSourceFactory
{
    private readonly Lazy<bool> _wgcSupported = new(IsWgcAvailable);

    /// <inheritdoc />
    public bool IsSupported(CaptureBackend backend) => backend switch
    {
        CaptureBackend.Automatic => true,
        CaptureBackend.WindowsGraphicsCapture => _wgcSupported.Value,
        CaptureBackend.DesktopDuplication => true,
        _ => false,
    };

    /// <inheritdoc />
    public CaptureBackend ResolveBackend(CaptureTarget target, CaptureBackend requested)
    {
        ArgumentNullException.ThrowIfNull(target);
        bool dxgiCan = target is MonitorCaptureTarget or RegionCaptureTarget;

        if (requested == CaptureBackend.DesktopDuplication)
        {
            return dxgiCan
                ? CaptureBackend.DesktopDuplication
                : throw new NotSupportedException($"Desktop Duplication cannot capture a {target.ModeName.ToLowerInvariant()}.");
        }

        if (_wgcSupported.Value)
        {
            return CaptureBackend.WindowsGraphicsCapture;
        }

        return dxgiCan
            ? CaptureBackend.DesktopDuplication
            : throw new NotSupportedException("Windows Graphics Capture is not available on this system, so window and full-desktop capture cannot run.");
    }

    /// <inheritdoc />
    public ICaptureSource Create(CaptureTarget target, CaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var backend = ResolveBackend(target, options.Backend);

        if (target is DesktopCaptureTarget desktop)
        {
            return new DesktopCompositeCaptureSource(
                graphics, desktop, options,
                child => Create(child, options with { Backend = backend }),
                loggerFactory.CreateLogger<DesktopCompositeCaptureSource>());
        }

        return backend == CaptureBackend.DesktopDuplication
            ? new DesktopDuplicationCaptureSource(graphics, clock, target, options, loggerFactory.CreateLogger<DesktopDuplicationCaptureSource>())
            : new WindowsGraphicsCaptureSource(graphics, target, options, loggerFactory.CreateLogger<WindowsGraphicsCaptureSource>());
    }

    private static bool IsWgcAvailable()
    {
        try
        {
            return GraphicsCaptureSession.IsSupported();
        }
        catch (TypeLoadException)
        {
            return false;
        }
    }
}
