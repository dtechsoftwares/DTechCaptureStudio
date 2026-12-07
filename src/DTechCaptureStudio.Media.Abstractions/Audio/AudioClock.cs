namespace DTechCaptureStudio.Media.Abstractions.Audio;

/// <summary>
/// Decides how many output sample frames the mixer must produce so audio stays on the same wall clock as the
/// video timeline: paused time is excluded, and output trails real time by a fixed latency so that capture
/// packets (which arrive in bursts) are buffered before they are needed.
/// </summary>
public sealed class AudioClock
{
    private readonly long _start;
    private readonly long _latencyTicks;
    private long _pausedTicks;
    private long? _pausedAt;

    public AudioClock(int sampleRate, long startTimestamp, TimeSpan latency)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        SampleRate = sampleRate;
        _start = startTimestamp;
        _latencyTicks = latency.Ticks;
    }

    public int SampleRate { get; }

    /// <summary>Sample frames produced so far; the next block starts at this index.</summary>
    public long FramesProduced { get; private set; }

    public bool IsPaused => _pausedAt is not null;

    public void Pause(long now) => _pausedAt ??= now;

    public void Resume(long now)
    {
        if (_pausedAt is { } at)
        {
            _pausedTicks += Math.Max(0, now - at);
            _pausedAt = null;
        }
    }

    /// <summary>Frames due now that have not been produced yet. Zero while paused.</summary>
    public int FramesDue(long now)
    {
        if (IsPaused)
        {
            return 0;
        }

        long elapsed = now - _start - _pausedTicks - _latencyTicks;
        if (elapsed <= 0)
        {
            return 0;
        }

        long target = elapsed * SampleRate / TimeSpan.TicksPerSecond;
        return (int)Math.Clamp(target - FramesProduced, 0, int.MaxValue);
    }

    /// <summary>Records that <paramref name="frames"/> were produced.</summary>
    public void Advance(int frames) => FramesProduced += frames;

    /// <summary>Presentation time of a frame index, in 100 ns units.</summary>
    public long TimeOf(long frameIndex) => frameIndex * TimeSpan.TicksPerSecond / SampleRate;
}
