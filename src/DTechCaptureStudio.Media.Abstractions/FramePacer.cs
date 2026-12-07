namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>
/// Turns irregular capture into a constant frame rate. Windows Graphics Capture only delivers a frame
/// when the screen changes, so the output stage asks the pacer, on each tick, how many output slots have
/// passed. One slot means "emit the newest frame (or repeat the last one)"; more than one means the
/// pipeline fell behind and the extra slots are counted as skipped.
/// </summary>
public sealed class FramePacer
{
    private readonly long _interval;
    private long _nextDeadline;

    /// <param name="framesPerSecond">Output frame rate.</param>
    /// <param name="startTimestamp">Clock time of the first output frame, in 100 ns ticks.</param>
    public FramePacer(int framesPerSecond, long startTimestamp)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(framesPerSecond, 1);
        FramesPerSecond = framesPerSecond;
        _interval = TimeSpan.TicksPerSecond / framesPerSecond;
        _nextDeadline = startTimestamp;
    }

    public int FramesPerSecond { get; }

    /// <summary>Length of one output frame in 100 ns ticks (rounded down).</summary>
    public long FrameInterval => _interval;

    /// <summary>Clock time at which the next output frame is due.</summary>
    public long NextDeadline => _nextDeadline;

    /// <summary>Output frames emitted so far.</summary>
    public long EmittedCount { get; private set; }

    /// <summary>Output slots that passed while the pipeline was late.</summary>
    public long SkippedCount { get; private set; }

    /// <summary>Presentation time of output frame <paramref name="index"/> relative to the start, exact for any rate.</summary>
    public long PresentationTime(long index) => index * TimeSpan.TicksPerSecond / FramesPerSecond;

    /// <summary>
    /// Checks the clock. Returns true when an output frame is due now; the caller then emits exactly one
    /// frame. Slots missed beyond the first are added to <see cref="SkippedCount"/>.
    /// </summary>
    public bool TryAdvance(long now)
    {
        if (now < _nextDeadline)
        {
            return false;
        }

        long slots = ((now - _nextDeadline) / _interval) + 1;
        SkippedCount += slots - 1;
        EmittedCount++;
        _nextDeadline += slots * _interval;
        return true;
    }

    /// <summary>Time to wait from <paramref name="now"/> until the next frame is due (zero if already due).</summary>
    public TimeSpan TimeUntilNext(long now) => TimeSpan.FromTicks(Math.Max(0, _nextDeadline - now));
}
