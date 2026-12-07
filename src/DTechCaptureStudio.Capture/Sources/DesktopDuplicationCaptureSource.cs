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
/// Fallback monitor and region capture with DXGI Desktop Duplication. Runs a dedicated thread that
/// acquires desktop images and copies them (cropped for regions) into pooled GPU textures.
/// The mouse pointer is not composited by this back end yet; that is tracked in the feature checklist.
/// </summary>
public sealed partial class DesktopDuplicationCaptureSource : CaptureSourceBase
{
    private const uint AcquireTimeoutMs = 100;
    private static readonly TimeSpan AccessLostRetryWindow = TimeSpan.FromSeconds(5);

    private readonly GraphicsDevice _graphics;
    private readonly IMediaClock _clock;
    private readonly ILogger _logger;
    private readonly DisplayMonitor _monitor;
    private readonly CancellationTokenSource _stop = new();

    private Thread? _thread;
    private IDXGIOutputDuplication? _duplication;
    private TexturePool? _texturePool;
    private ScreenRect _crop;

    public DesktopDuplicationCaptureSource(GraphicsDevice graphics, IMediaClock clock, CaptureTarget target, CaptureOptions options, ILogger logger)
        : base(target, CaptureBackend.DesktopDuplication, options)
    {
        _graphics = graphics;
        _clock = clock;
        _logger = logger;
        _monitor = target switch
        {
            MonitorCaptureTarget m => m.Monitor,
            RegionCaptureTarget r => r.Monitor,
            _ => throw new NotSupportedException("Desktop Duplication captures a monitor or a region of one."),
        };
    }

    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Options.CaptureCursor)
        {
            LogCursorNotSupported();
        }

        _duplication = CreateDuplication(out var desktopSize);
        _crop = Target is RegionCaptureTarget region
            ? ClampCrop(region.Region, desktopSize)
            : new ScreenRect(0, 0, desktopSize.Width & ~1, desktopSize.Height & ~1);
        FrameSize = new Resolution(_crop.Width, _crop.Height);
        _texturePool = new TexturePool(_graphics.Device, FrameSize, Format.B8G8R8A8_UNorm, Options.QueueCapacity + 3);

        _thread = new Thread(CaptureLoop) { IsBackground = true, Name = "DXGI capture", Priority = ThreadPriority.AboveNormal };
        MarkStarted();
        _thread.Start();
        LogStarted(Target.ModeName, FrameSize);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override void StopNative()
    {
        _stop.Cancel();
        if (_thread is not null && _thread != Thread.CurrentThread)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }
    }

    /// <inheritdoc />
    protected override ValueTask ReleaseResourcesAsync()
    {
        _duplication?.Dispose();
        _texturePool?.Dispose();
        _stop.Dispose();
        return ValueTask.CompletedTask;
    }

    private static ScreenRect ClampCrop(ScreenRect region, Resolution desktop)
    {
        var clamped = region.Intersect(new ScreenRect(0, 0, desktop.Width, desktop.Height));
        if (clamped.IsEmpty)
        {
            throw new ArgumentException($"Region {region} lies outside the monitor.", nameof(region));
        }

        return clamped with { Width = clamped.Width & ~1, Height = clamped.Height & ~1 };
    }

    private IDXGIOutputDuplication CreateDuplication(out Resolution desktopSize)
    {
        using var dxgiDevice = _graphics.Device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        for (uint i = 0; adapter.EnumOutputs(i, out var output).Success; i++)
        {
            using (output)
            {
                var desc = output.Description;
                if (desc.Monitor != _monitor.Handle)
                {
                    continue;
                }

                using var output1 = output.QueryInterface<IDXGIOutput1>();
                var duplication = output1.DuplicateOutput(_graphics.Device);
                var mode = duplication.Description.ModeDescription;
                desktopSize = new Resolution((int)mode.Width, (int)mode.Height);
                if (duplication.Description.Rotation is not (ModeRotation.Identity or ModeRotation.Unspecified))
                {
                    duplication.Dispose();
                    throw new NotSupportedException("Desktop Duplication does not support rotated displays yet. Use Windows Graphics Capture.");
                }

                return duplication;
            }
        }

        throw new NotSupportedException(
            $"{_monitor.FriendlyName} is connected to a different graphics adapter than {_graphics.AdapterName}. Use Windows Graphics Capture.");
    }

    private void CaptureLoop()
    {
        var token = _stop.Token;
        DateTime? accessLostSince = null;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var duplication = _duplication;
                if (duplication is null)
                {
                    // Access was lost (mode change, UAC or lock screen); try to re-duplicate.
                    try
                    {
                        _duplication = CreateDuplication(out var size);
                        if (size.Width < _crop.Right || size.Height < _crop.Bottom)
                        {
                            throw new InvalidOperationException($"Display mode changed to {size}; the capture area no longer fits.");
                        }

                        accessLostSince = null;
                        LogAccessRestored();
                    }
                    catch (SharpGenException ex)
                    {
                        accessLostSince ??= DateTime.UtcNow;
                        if (DateTime.UtcNow - accessLostSince > AccessLostRetryWindow)
                        {
                            throw new InvalidOperationException("Desktop Duplication access could not be restored.", ex);
                        }

                        token.WaitHandle.WaitOne(200);
                    }

                    continue;
                }

                var result = duplication.AcquireNextFrame(AcquireTimeoutMs, out var info, out var resource);
                if (result == Vortice.DXGI.ResultCode.WaitTimeout)
                {
                    continue;
                }

                if (result == Vortice.DXGI.ResultCode.AccessLost)
                {
                    LogAccessLost();
                    duplication.Dispose();
                    _duplication = null;
                    continue;
                }

                result.CheckError();
                try
                {
                    // LastPresentTime is 0 when only the pointer moved; there is no new desktop image.
                    if (info.LastPresentTime != 0 && resource is not null)
                    {
                        CopyFrame(resource, _clock.FromPerformanceCounter(info.LastPresentTime));
                    }
                }
                finally
                {
                    resource?.Dispose();
                    duplication.ReleaseFrame();
                }
            }
        }
        catch (Exception ex) when (ex is SharpGenException or InvalidOperationException)
        {
            bool lost = _graphics.RecoverIfLost();
            LogCaptureFailed(ex);
            End(lost ? CaptureEndReason.DeviceLost : CaptureEndReason.Failed, ex);
        }
    }

    private void CopyFrame(IDXGIResource resource, long timestamp)
    {
        using var source = resource.QueryInterface<ID3D11Texture2D>();
        var crop = _crop;
        Publish(_texturePool!.CreateFrame(timestamp, destination =>
        {
            using var scope = _graphics.EnterContext();
            _graphics.Context.CopySubresourceRegion(destination, 0, 0, 0, 0, source, 0, new Box(crop.X, crop.Y, 0, crop.Right, crop.Bottom, 1));
        }));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Desktop Duplication started: {Mode}, {Size}")]
    private partial void LogStarted(string mode, Resolution size);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desktop Duplication does not capture the mouse pointer yet; recording without it")]
    private partial void LogCursorNotSupported();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desktop Duplication access lost (display mode change, UAC or lock screen); retrying")]
    private partial void LogAccessLost();

    [LoggerMessage(Level = LogLevel.Information, Message = "Desktop Duplication access restored")]
    private partial void LogAccessRestored();

    [LoggerMessage(Level = LogLevel.Error, Message = "Desktop Duplication capture failed")]
    private partial void LogCaptureFailed(Exception exception);
}
