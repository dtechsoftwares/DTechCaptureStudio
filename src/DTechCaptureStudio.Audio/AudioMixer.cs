using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Media.Abstractions.Audio;
using DTechCaptureStudio.Platform.Windows.Timing;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Audio;

/// <summary>Live level of one audio source.</summary>
public sealed record AudioLevel(string Name, AudioDeviceKind Kind, float Peak, bool IsMuted, bool HasFailed);

/// <summary>
/// Mixes system sound and microphone into one 48 kHz stereo 16-bit stream on its own thread, paced by the
/// media clock so audio stays aligned with the video timeline. Sources that deliver nothing (loopback while
/// the PC is silent, or an unplugged mic) contribute silence instead of stalling the mix.
/// </summary>
public sealed partial class AudioMixer : IDisposable
{
    public const int SampleRate = WasapiAudioSource.OutputSampleRate;
    public const int Channels = WasapiAudioSource.OutputChannels;

    private static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(10);
    private const int MaxBufferedFrames = SampleRate * 3 / 10; // 300 ms: beyond this a source is drifting ahead
    private const int TargetBufferedFrames = SampleRate / 10;

    private readonly IMediaClock _clock;
    private readonly ILogger _logger;
    private readonly Action<ReadOnlyMemory<short>, long> _sink;
    private readonly List<WasapiAudioSource> _sources = [];
    private readonly float[] _gains;
    private readonly bool[] _muted;
    private readonly Lock _clockGate = new();
    private Thread? _thread;
    private AudioClock? _audioClock;
    private volatile bool _stop;

    /// <summary>Opens every requested device. <paramref name="sink"/> receives each mixed block and its first sample frame index, on the mixer thread.</summary>
    public AudioMixer(AudioRequest request, IMediaClock clock, ILoggerFactory loggerFactory, Action<ReadOnlyMemory<short>, long> sink)
    {
        ArgumentNullException.ThrowIfNull(request);
        _clock = clock;
        _logger = loggerFactory.CreateLogger<AudioMixer>();
        _sink = sink;
        try
        {
            foreach (var source in request.Sources)
            {
                _sources.Add(new WasapiAudioSource(source, loggerFactory.CreateLogger<WasapiAudioSource>()));
            }
        }
        catch
        {
            foreach (var created in _sources)
            {
                created.Dispose();
            }

            throw;
        }

        _gains = request.Sources.Select(s => (float)Core.Settings.AudioSettings.ClampVolume(s.Volume)).ToArray();
        _muted = new bool[_sources.Count];
    }

    /// <summary>Sample frames written so far.</summary>
    public long FramesWritten => _audioClock?.FramesProduced ?? 0;

    /// <summary>Starts capturing; the stream's time zero is <paramref name="startTimestamp"/> on the media clock.</summary>
    public void Start(long startTimestamp)
    {
        _audioClock = new AudioClock(SampleRate, startTimestamp, Latency);
        foreach (var source in _sources)
        {
            source.Start();
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "Audio mixer", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    public void Pause()
    {
        lock (_clockGate)
        {
            _audioClock?.Pause(_clock.Now);
        }
    }

    public void Resume()
    {
        lock (_clockGate)
        {
            _audioClock?.Resume(_clock.Now);
        }
    }

    public void SetVolume(int sourceIndex, double volume) => _gains[sourceIndex] = (float)Core.Settings.AudioSettings.ClampVolume(volume);

    public void SetMuted(int sourceIndex, bool muted) => _muted[sourceIndex] = muted;

    public IReadOnlyList<AudioLevel> GetLevels() => _sources
        .Select((s, i) => new AudioLevel(s.Name, s.Request.Kind, _muted[i] ? 0 : Math.Min(1f, s.Peak * _gains[i]), _muted[i], s.Failure is not null))
        .ToList();

    /// <summary>Stops capture and writes the remaining audio up to now. Call before finalizing the file.</summary>
    public void Stop()
    {
        _stop = true;
        _thread?.Join(TimeSpan.FromSeconds(2));
        foreach (var source in _sources)
        {
            source.Stop();
        }
    }

    public void Dispose()
    {
        Stop();
        foreach (var source in _sources)
        {
            source.Dispose();
        }
    }

    private void Run()
    {
        using var timer = new HighResolutionTimer();
        var mix = new float[SampleRate * Channels];
        var scratch = new float[SampleRate * Channels];
        var pcm = new short[SampleRate * Channels];
        try
        {
            while (!_stop)
            {
                MixDue(mix, scratch, pcm);
                timer.Sleep(Tick);
            }

            MixDue(mix, scratch, pcm);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SharpGen.Runtime.SharpGenException or InvalidOperationException)
        {
            // The writer closed or failed; the video keeps whatever audio was written.
            LogMixFailed(ex);
        }
    }

    private void MixDue(float[] mix, float[] scratch, short[] pcm)
    {
        int frames;
        long first;
        lock (_clockGate)
        {
            var audioClock = _audioClock!;
            if (audioClock.IsPaused)
            {
                foreach (var source in _sources)
                {
                    source.Buffer.Clear();
                }

                return;
            }

            frames = Math.Min(audioClock.FramesDue(_clock.Now), SampleRate);
            first = audioClock.FramesProduced;
            if (frames == 0)
            {
                return;
            }

            audioClock.Advance(frames);
        }

        int samples = frames * Channels;
        Array.Clear(mix, 0, samples);
        for (int i = 0; i < _sources.Count; i++)
        {
            var buffer = _sources[i].Buffer;
            int dropped = buffer.Count > (MaxBufferedFrames + frames) * Channels
                ? buffer.TrimTo((TargetBufferedFrames + frames) * Channels)
                : 0;
            if (dropped > 0)
            {
                LogDrift(_sources[i].Name, dropped / Channels);
            }

            int read = buffer.Read(scratch.AsSpan(0, samples));
            if (!_muted[i])
            {
                AudioMath.MixInto(mix.AsSpan(0, samples), scratch.AsSpan(0, read), _gains[i]);
            }
        }

        AudioMath.ToPcm16(mix.AsSpan(0, samples), pcm);
        _sink(pcm.AsMemory(0, samples), first);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Audio source {Name} was ahead; dropped {Frames} frames to stay in sync")]
    private partial void LogDrift(string name, int frames);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Audio mixing stopped")]
    private partial void LogMixFailed(Exception exception);
}
