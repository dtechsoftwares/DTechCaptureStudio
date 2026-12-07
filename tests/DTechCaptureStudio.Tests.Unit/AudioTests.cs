using DTechCaptureStudio.Media.Abstractions.Audio;

namespace DTechCaptureStudio.Tests.Unit;

public class AudioRingBufferTests
{
    [Fact]
    public void Reads_back_in_order_across_the_wrap()
    {
        var ring = new AudioRingBuffer(4);
        ring.Write([1, 2, 3]);
        var first = new float[2];
        ring.Read(first);
        ring.Write([4, 5, 6]);

        var rest = new float[4];
        int n = ring.Read(rest);

        Assert.Equal([1f, 2f], first);
        Assert.Equal(4, n);
        Assert.Equal([3f, 4f, 5f, 6f], rest);
    }

    [Fact]
    public void Overflow_drops_the_oldest_samples()
    {
        var ring = new AudioRingBuffer(4);
        ring.Write([1, 2, 3]);
        ring.Write([4, 5, 6]);

        var all = new float[4];
        ring.Read(all);

        Assert.Equal([3f, 4f, 5f, 6f], all);
        Assert.Equal(2, ring.Overflowed);
    }

    [Fact]
    public void TrimTo_keeps_the_newest_samples()
    {
        var ring = new AudioRingBuffer(8);
        ring.Write([1, 2, 3, 4, 5]);

        Assert.Equal(3, ring.TrimTo(2));
        var rest = new float[4];
        Assert.Equal(2, ring.Read(rest));
        Assert.Equal(4f, rest[0]);
    }
}

public class AudioMathTests
{
    [Fact]
    public void MixInto_adds_scaled_samples()
    {
        float[] mix = [0.1f, 0.2f];
        AudioMath.MixInto(mix, [0.5f, -0.5f], 0.5f);

        Assert.Equal(0.35f, mix[0], 5);
        Assert.Equal(-0.05f, mix[1], 5);
    }

    [Fact]
    public void ToPcm16_clips_instead_of_wrapping()
    {
        var pcm = new short[3];
        AudioMath.ToPcm16([1.5f, -2f, 0.5f], pcm);

        Assert.Equal([short.MaxValue, (short)-short.MaxValue, (short)16384], pcm);
    }

    [Fact]
    public void ToStereo_duplicates_mono_and_drops_extra_channels()
    {
        var mono = new float[4];
        Assert.Equal(4, AudioMath.ToStereo([0.1f, 0.2f], 1, mono));
        Assert.Equal([0.1f, 0.1f, 0.2f, 0.2f], mono);

        var surround = new float[2];
        Assert.Equal(2, AudioMath.ToStereo([1, 2, 3, 4, 5, 6], 6, surround));
        Assert.Equal([1f, 2f], surround);
    }

    [Fact]
    public void Peak_is_the_largest_magnitude()
    {
        Assert.Equal(0.8f, AudioMath.Peak([0.1f, -0.8f, 0.3f]));
    }
}

public class AudioClockTests
{
    private const long Second = TimeSpan.TicksPerSecond;

    [Fact]
    public void Output_trails_real_time_by_the_latency()
    {
        var clock = new AudioClock(48_000, 0, TimeSpan.FromMilliseconds(100));

        Assert.Equal(0, clock.FramesDue(Second / 20));
        Assert.Equal(48_000, clock.FramesDue(Second + (Second / 10)));
    }

    [Fact]
    public void Advance_reduces_what_is_due()
    {
        var clock = new AudioClock(48_000, 0, TimeSpan.Zero);
        clock.Advance(480);

        Assert.Equal(480, clock.FramesDue(Second / 50));
        Assert.Equal(TimeSpan.FromMilliseconds(10).Ticks, clock.TimeOf(480));
    }

    [Fact]
    public void Paused_time_is_excluded()
    {
        var clock = new AudioClock(1_000, 0, TimeSpan.Zero);
        clock.Advance(clock.FramesDue(Second));
        clock.Pause(Second);

        Assert.Equal(0, clock.FramesDue(5 * Second));
        clock.Resume(5 * Second);

        Assert.Equal(500, clock.FramesDue((5 * Second) + (Second / 2)));
    }
}
