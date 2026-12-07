namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>
/// Maps wall-clock time to constant-frame-rate output frames. Slot <c>n</c> is due at
/// <c>start + n / fps</c>; pausing removes slots from the output so the file has no gap, and slots the
/// recorder could not service in time are counted as missed while later frames keep their true timestamps.
/// </summary>
public sealed class RecordingTimeline
{
    private readonly long _start;
    private long _nextSlot;
    private long _lastOutputIndex = -1;

    public RecordingTimeline(int framesPerSecond, long startTimestamp)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(framesPerSecond, 1);
        FramesPerSecond = framesPerSecond;
        _start = startTimestamp;
    }

    public int FramesPerSecond { get; }

    /// <summary>Frames handed out for writing.</summary>
    public long FramesWritten { get; private set; }

    /// <summary>Slots skipped because the recorder was late (encoder or GPU too slow).</summary>
    public long MissedSlots { get; private set; }

    /// <summary>Slots that fell inside a pause.</summary>
    public long PausedSlots { get; private set; }

    /// <summary>Length of the recorded video so far.</summary>
    public TimeSpan RecordedDuration => TimeSpan.FromTicks((_lastOutputIndex + 1) * TimeSpan.TicksPerSecond / FramesPerSecond);

    /// <summary>
    /// Call whenever the recorder wakes. Returns true when a frame is due, with its output index; consecutive
    /// indices are 1/fps apart. While <paramref name="paused"/>, due slots are consumed and nothing is written.
    /// </summary>
    public bool TryTick(long now, bool paused, out long outputIndex)
    {
        outputIndex = -1;
        if (now < _start)
        {
            return false;
        }

        long currentSlot = (now - _start) * FramesPerSecond / TimeSpan.TicksPerSecond;
        if (currentSlot < _nextSlot)
        {
            return false;
        }

        long advanced = currentSlot - _nextSlot + 1;
        _nextSlot = currentSlot + 1;
        if (paused)
        {
            PausedSlots += advanced;
            return false;
        }

        MissedSlots += advanced - 1;
        outputIndex = currentSlot - PausedSlots;
        _lastOutputIndex = outputIndex;
        FramesWritten++;
        return true;
    }

    /// <summary>Time until the next slot is due.</summary>
    public TimeSpan TimeUntilNext(long now)
    {
        long due = _start + ((_nextSlot * TimeSpan.TicksPerSecond) + FramesPerSecond - 1) / FramesPerSecond;
        return TimeSpan.FromTicks(Math.Max(0, due - now));
    }
}
