using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;

namespace DTechCaptureStudio.Tests.Unit;

public class FrameChannelTests
{
    private static VideoFrame Frame(long timestamp, List<long> released) =>
        new((nint)timestamp, Resolution.FullHd1080, VideoPixelFormat.Bgra8, timestamp, f => released.Add(f.Timestamp));

    [Fact]
    public void Full_queue_drops_and_releases_the_oldest_frame()
    {
        var released = new List<long>();
        using var channel = new FrameChannel(2);

        channel.Write(Frame(1, released));
        channel.Write(Frame(2, released));
        channel.Write(Frame(3, released));

        Assert.Equal(1, channel.DroppedCount);
        Assert.Equal([1L], released);
        Assert.True(channel.Reader.TryRead(out var first));
        Assert.Equal(2, first.Timestamp);
        first.Dispose();
    }

    [Fact]
    public void Dispose_releases_frames_still_queued()
    {
        var released = new List<long>();
        var channel = new FrameChannel(4);
        channel.Write(Frame(1, released));
        channel.Write(Frame(2, released));

        channel.Dispose();

        Assert.Equal([1L, 2L], released.Order());
    }

    [Fact]
    public void Write_after_complete_releases_the_frame()
    {
        var released = new List<long>();
        using var channel = new FrameChannel(2);
        channel.Complete();

        Assert.False(channel.Write(Frame(7, released)));
        Assert.Equal([7L], released);
    }
}
