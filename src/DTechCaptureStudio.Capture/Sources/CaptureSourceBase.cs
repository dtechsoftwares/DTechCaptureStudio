using System.Diagnostics;
using System.Threading.Channels;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;

namespace DTechCaptureStudio.Capture.Sources;

/// <summary>Shared bookkeeping for capture sources: frame channel, counters and the one-shot Ended event.</summary>
public abstract class CaptureSourceBase : ICaptureSource
{
    private readonly Stopwatch _elapsed = new();
    private long _captured;
    private long _poolExhausted;
    private int _ended;

    protected CaptureSourceBase(CaptureTarget target, CaptureBackend backend, CaptureOptions options)
    {
        Target = target ?? throw new ArgumentNullException(nameof(target));
        Options = options ?? throw new ArgumentNullException(nameof(options));
        Backend = backend;
        Channel = new FrameChannel(options.QueueCapacity);
    }

    /// <inheritdoc />
    public CaptureTarget Target { get; }

    /// <inheritdoc />
    public CaptureBackend Backend { get; }

    /// <inheritdoc />
    public Resolution FrameSize { get; protected set; }

    /// <inheritdoc />
    public ChannelReader<VideoFrame> Frames => Channel.Reader;

    /// <inheritdoc />
    public event EventHandler<CaptureEndedEventArgs>? Ended;

    protected CaptureOptions Options { get; }

    protected FrameChannel Channel { get; }

    /// <summary>True between a successful start and the end of capture.</summary>
    protected bool IsRunning => _elapsed.IsRunning && Volatile.Read(ref _ended) == 0;

    /// <inheritdoc />
    public abstract Task StartAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public Task StopAsync()
    {
        End(CaptureEndReason.Stopped);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public CaptureStatistics GetStatistics()
    {
        var elapsed = _elapsed.Elapsed;
        long captured = Interlocked.Read(ref _captured);
        long dropped = Channel.DroppedCount + Interlocked.Read(ref _poolExhausted);
        double fps = elapsed.TotalSeconds > 0.5 ? captured / elapsed.TotalSeconds : 0;
        return new CaptureStatistics(captured, dropped, fps, elapsed);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        End(CaptureEndReason.Stopped);
        await ReleaseResourcesAsync().ConfigureAwait(false);
        Channel.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Marks the clock start once the native session is running.</summary>
    protected void MarkStarted() => _elapsed.Start();

    /// <summary>Queues a captured frame, or counts a drop when no pooled texture was free.</summary>
    protected void Publish(VideoFrame? frame)
    {
        if (frame is null)
        {
            Interlocked.Increment(ref _poolExhausted);
            return;
        }

        if (Channel.Write(frame))
        {
            Interlocked.Increment(ref _captured);
        }
    }

    /// <summary>Ends capture once: releases native resources, completes the channel and raises <see cref="Ended"/>.</summary>
    protected void End(CaptureEndReason reason, Exception? error = null)
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0)
        {
            return;
        }

        _elapsed.Stop();
        StopNative();
        Channel.Complete(reason is CaptureEndReason.Failed or CaptureEndReason.DeviceLost ? error : null);
        Ended?.Invoke(this, new CaptureEndedEventArgs(reason, error));
    }

    /// <summary>Stops the native capture session. Called once, from any thread.</summary>
    protected abstract void StopNative();

    /// <summary>Releases remaining native resources.</summary>
    protected virtual ValueTask ReleaseResourcesAsync() => ValueTask.CompletedTask;
}
