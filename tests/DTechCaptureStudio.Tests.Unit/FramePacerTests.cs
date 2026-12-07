using DTechCaptureStudio.Media.Abstractions;

namespace DTechCaptureStudio.Tests.Unit;

public class FramePacerTests
{
    private const long Second = TimeSpan.TicksPerSecond;

    [Fact]
    public void Emits_one_frame_per_interval()
    {
        var pacer = new FramePacer(30, 0);

        Assert.True(pacer.TryAdvance(0));
        Assert.False(pacer.TryAdvance(Second / 60));
        Assert.True(pacer.TryAdvance(pacer.FrameInterval));
        Assert.Equal(2, pacer.EmittedCount);
        Assert.Equal(0, pacer.SkippedCount);
    }

    [Fact]
    public void Counts_slots_missed_during_a_stall()
    {
        var pacer = new FramePacer(60, 0);
        pacer.TryAdvance(0);

        Assert.True(pacer.TryAdvance(pacer.FrameInterval * 5));

        Assert.Equal(4, pacer.SkippedCount);
        Assert.Equal(pacer.FrameInterval * 6, pacer.NextDeadline);
    }

    [Fact]
    public void Presentation_times_do_not_drift()
    {
        var pacer = new FramePacer(30, 0);

        Assert.Equal(Second * 100, pacer.PresentationTime(3000));
    }

    [Fact]
    public void Rejects_zero_fps()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FramePacer(0, 0));
    }
}
