namespace DTechCaptureStudio.Media.Abstractions.Audio;

/// <summary>
/// Thread-safe FIFO of interleaved float samples between a capture callback (writer) and the mixer (reader).
/// When full, the oldest samples are discarded and counted, so a stalled reader never blocks capture.
/// </summary>
public sealed class AudioRingBuffer
{
    private readonly float[] _buffer;
    private readonly Lock _gate = new();
    private int _start;
    private int _count;

    public AudioRingBuffer(int capacitySamples)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacitySamples, 1);
        _buffer = new float[capacitySamples];
    }

    public int Capacity => _buffer.Length;

    /// <summary>Samples waiting to be read.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    /// <summary>Samples discarded because the buffer was full.</summary>
    public long Overflowed { get; private set; }

    public void Write(ReadOnlySpan<float> samples)
    {
        lock (_gate)
        {
            if (samples.Length >= _buffer.Length)
            {
                Overflowed += _count + samples.Length - _buffer.Length;
                samples[^_buffer.Length..].CopyTo(_buffer);
                _start = 0;
                _count = _buffer.Length;
                return;
            }

            int overflow = _count + samples.Length - _buffer.Length;
            if (overflow > 0)
            {
                Discard(overflow);
                Overflowed += overflow;
            }

            int end = (_start + _count) % _buffer.Length;
            int first = Math.Min(samples.Length, _buffer.Length - end);
            samples[..first].CopyTo(_buffer.AsSpan(end));
            samples[first..].CopyTo(_buffer);
            _count += samples.Length;
        }
    }

    /// <summary>Reads up to <paramref name="destination"/>.Length samples; returns how many were read.</summary>
    public int Read(Span<float> destination)
    {
        lock (_gate)
        {
            int n = Math.Min(destination.Length, _count);
            int first = Math.Min(n, _buffer.Length - _start);
            _buffer.AsSpan(_start, first).CopyTo(destination);
            _buffer.AsSpan(0, n - first).CopyTo(destination[first..]);
            Discard(n);
            return n;
        }
    }

    /// <summary>Drops the oldest samples so at most <paramref name="maxSamples"/> remain; returns how many were dropped.</summary>
    public int TrimTo(int maxSamples)
    {
        lock (_gate)
        {
            int drop = Math.Max(0, _count - maxSamples);
            Discard(drop);
            return drop;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _start = 0;
            _count = 0;
        }
    }

    private void Discard(int n)
    {
        _start = (_start + n) % _buffer.Length;
        _count -= n;
    }
}
