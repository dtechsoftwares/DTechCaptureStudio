using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>Options for a capture session.</summary>
/// <param name="Backend">Which Windows API to use.</param>
/// <param name="CaptureCursor">Include the mouse pointer drawn by Windows.</param>
/// <param name="ShowCaptureBorder">Ask Windows to draw its yellow capture border (Windows 11 lets apps turn it off).</param>
/// <param name="QueueCapacity">Frames buffered before the oldest is dropped.</param>
public sealed record CaptureOptions(
    CaptureBackend Backend = CaptureBackend.Automatic,
    bool CaptureCursor = true,
    bool ShowCaptureBorder = false,
    int QueueCapacity = 4);

/// <summary>Why a capture session ended.</summary>
public enum CaptureEndReason
{
    Stopped,
    TargetClosed,
    DeviceLost,
    Failed,
}

/// <summary>Arguments of <see cref="ICaptureSource.Ended"/>.</summary>
public sealed class CaptureEndedEventArgs(CaptureEndReason reason, Exception? error = null) : EventArgs
{
    public CaptureEndReason Reason { get; } = reason;

    public Exception? Error { get; } = error;
}

/// <summary>Live counters of a capture session.</summary>
public sealed record CaptureStatistics(long FramesCaptured, long FramesDropped, double AverageFramesPerSecond, TimeSpan Elapsed);

/// <summary>
/// Delivers GPU frames for one <see cref="CaptureTarget"/>. Frames arrive on <see cref="Frames"/>
/// in capture order; each one must be disposed by the reader.
/// </summary>
public interface ICaptureSource : IAsyncDisposable
{
    CaptureTarget Target { get; }

    /// <summary>The API actually in use.</summary>
    CaptureBackend Backend { get; }

    /// <summary>Size of delivered frames. May change for window capture when the window is resized.</summary>
    Resolution FrameSize { get; }

    /// <summary>The frame queue.</summary>
    System.Threading.Channels.ChannelReader<VideoFrame> Frames { get; }

    /// <summary>Raised once when capture stops for any reason.</summary>
    event EventHandler<CaptureEndedEventArgs>? Ended;

    /// <summary>Starts capturing.</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Stops capturing and completes <see cref="Frames"/>.</summary>
    Task StopAsync();

    /// <summary>Current counters.</summary>
    CaptureStatistics GetStatistics();
}

/// <summary>Creates capture sources and reports which back ends work on this PC.</summary>
public interface ICaptureSourceFactory
{
    /// <summary>True when <paramref name="backend"/> can be used on this system.</summary>
    bool IsSupported(CaptureBackend backend);

    /// <summary>Resolves <see cref="CaptureBackend.Automatic"/> for <paramref name="target"/>.</summary>
    CaptureBackend ResolveBackend(CaptureTarget target, CaptureBackend requested);

    /// <summary>Creates a source; call <see cref="ICaptureSource.StartAsync"/> to begin.</summary>
    ICaptureSource Create(CaptureTarget target, CaptureOptions options);
}
