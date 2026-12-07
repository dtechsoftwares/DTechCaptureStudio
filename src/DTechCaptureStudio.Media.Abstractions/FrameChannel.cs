using System.Threading.Channels;

namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>
/// A bounded queue between pipeline stages. When the consumer falls behind, the oldest frame is
/// dropped and disposed so memory stays flat; drops are counted for the performance display.
/// </summary>
public sealed class FrameChannel : IDisposable
{
    private readonly Channel<VideoFrame> _channel;
    private long _dropped;
    private long _written;

    public FrameChannel(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        Capacity = capacity;
        _channel = Channel.CreateBounded<VideoFrame>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = true,
            },
            dropped =>
            {
                Interlocked.Increment(ref _dropped);
                dropped.Dispose();
            });
    }

    /// <summary>Maximum frames held.</summary>
    public int Capacity { get; }

    /// <summary>Reader side for the next stage.</summary>
    public ChannelReader<VideoFrame> Reader => _channel.Reader;

    /// <summary>Frames dropped because the consumer was too slow.</summary>
    public long DroppedCount => Interlocked.Read(ref _dropped);

    /// <summary>Frames accepted into the queue.</summary>
    public long WrittenCount => Interlocked.Read(ref _written);

    /// <summary>Adds a frame. If the queue is closed, the frame is disposed and false is returned.</summary>
    public bool Write(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_channel.Writer.TryWrite(frame))
        {
            Interlocked.Increment(ref _written);
            return true;
        }

        frame.Dispose();
        return false;
    }

    /// <summary>Signals that no more frames will arrive.</summary>
    public void Complete(Exception? error = null) => _channel.Writer.TryComplete(error);

    /// <summary>Completes the queue and disposes any frames still waiting.</summary>
    public void Dispose()
    {
        Complete();
        while (_channel.Reader.TryRead(out var frame))
        {
            frame.Dispose();
        }
    }
}
