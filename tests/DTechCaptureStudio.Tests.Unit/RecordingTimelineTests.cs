using DTechCaptureStudio.Media.Abstractions;

namespace DTechCaptureStudio.Tests.Unit;

public class RecordingTimelineTests
{
    private const long Start = 1_000_000;

    // Slot n is due at the first tick at or after n / fps.
    private static long At(int fps, long slot) => Start + (((slot * TimeSpan.TicksPerSecond) + fps - 1) / fps);

    [Fact]
    public void Each_slot_yields_consecutive_indices()
    {
        var timeline = new RecordingTimeline(30, Start);
        var indices = new List<long>();

        for (long slot = 0; slot < 90; slot++)
        {
            Assert.True(timeline.TryTick(At(30, slot), paused: false, out long index));
            Assert.False(timeline.TryTick(At(30, slot) + 1, paused: false, out _));
            indices.Add(index);
        }

        Assert.Equal(Enumerable.Range(0, 90).Select(i => (long)i), indices);
        Assert.Equal(TimeSpan.FromSeconds(3), timeline.RecordedDuration);
        Assert.Equal(0, timeline.MissedSlots);
    }

    [Fact]
    public void Pause_removes_time_from_the_output()
    {
        var timeline = new RecordingTimeline(10, Start);
        for (long slot = 0; slot < 10; slot++)
        {
            timeline.TryTick(At(10, slot), paused: false, out _);
        }

        for (long slot = 10; slot < 60; slot++)
        {
            Assert.False(timeline.TryTick(At(10, slot), paused: true, out _));
        }

        Assert.True(timeline.TryTick(At(10, 60), paused: false, out long resumed));

        Assert.Equal(10, resumed);
        Assert.Equal(50, timeline.PausedSlots);
        Assert.Equal(TimeSpan.FromSeconds(1.1), timeline.RecordedDuration);
    }

    [Fact]
    public void Late_wakeups_count_missed_slots_and_keep_true_timestamps()
    {
        var timeline = new RecordingTimeline(60, Start);
        timeline.TryTick(At(60, 0), paused: false, out _);

        Assert.True(timeline.TryTick(At(60, 4) + 10, paused: false, out long index));

        Assert.Equal(4, index);
        Assert.Equal(3, timeline.MissedSlots);
        Assert.Equal(2, timeline.FramesWritten);
    }

    [Fact]
    public void Time_until_next_points_at_the_next_slot()
    {
        var timeline = new RecordingTimeline(25, Start);
        timeline.TryTick(Start, paused: false, out _);

        Assert.Equal(TimeSpan.FromMilliseconds(40), timeline.TimeUntilNext(Start));
        Assert.Equal(TimeSpan.Zero, timeline.TimeUntilNext(Start + TimeSpan.TicksPerSecond));
    }
}
