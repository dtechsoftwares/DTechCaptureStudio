using System.Diagnostics;

namespace DTechCaptureStudio.Media.Abstractions;

/// <summary>
/// The single time base for every captured video frame and audio buffer. Values are 100-nanosecond
/// ticks derived from the high-resolution performance counter (QueryPerformanceCounter on Windows),
/// which is also the clock Windows Graphics Capture, DXGI and WASAPI timestamps use.
/// </summary>
public interface IMediaClock
{
    /// <summary>Current time in 100 ns ticks.</summary>
    long Now { get; }

    /// <summary>Converts a raw performance-counter value to 100 ns ticks on this clock.</summary>
    long FromPerformanceCounter(long counterValue);
}

/// <summary>Default clock backed by <see cref="Stopwatch"/>, which wraps QueryPerformanceCounter.</summary>
public sealed class PerformanceCounterClock : IMediaClock
{
    private static readonly double TicksPerCount = (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency;

    /// <inheritdoc />
    public long Now => FromPerformanceCounter(Stopwatch.GetTimestamp());

    /// <inheritdoc />
    public long FromPerformanceCounter(long counterValue) =>
        Stopwatch.Frequency == TimeSpan.TicksPerSecond ? counterValue : (long)(counterValue * TicksPerCount);
}
