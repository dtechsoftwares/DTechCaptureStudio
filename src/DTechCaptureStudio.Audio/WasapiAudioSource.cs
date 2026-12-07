using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Media.Abstractions.Audio;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace DTechCaptureStudio.Audio;

/// <summary>
/// Captures one WASAPI endpoint in shared mode (loopback for output devices) and converts it to 48 kHz
/// stereo float in a ring buffer for the mixer. Device loss is reported, not thrown, so the recording continues.
/// </summary>
public sealed partial class WasapiAudioSource : IDisposable
{
    public const int OutputSampleRate = 48_000;
    public const int OutputChannels = 2;

    private readonly ILogger _logger;
    private readonly MMDevice _device;
    private readonly WasapiRecorder _capture;
    private readonly WdlResampler? _resampler;
    private readonly int _inputChannels;
    private readonly SampleReader _read;
    private float[] _floats = [];
    private float[] _stereo = [];
    private float[] _resampled = [];

    public WasapiAudioSource(AudioSourceRequest request, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request = request;
        _logger = logger;
        _device = AudioDeviceService.Open(request.Kind, request.DeviceId);
        Name = _device.FriendlyName;
        try
        {
            var builder = new WasapiRecorderBuilder().WithDevice(_device).WithSharedMode().WithBufferLength(50);
            _capture = (request.Kind == AudioDeviceKind.Output ? builder.WithLoopbackCapture() : builder.WithEventSync()).Build();
            var format = _capture.WaveFormat;
            _read = SampleReader.For(format);
            _inputChannels = format.Channels;
            if (format.SampleRate != OutputSampleRate)
            {
                _resampler = new WdlResampler();
                _resampler.SetMode(true, 2, false, 64, 32);
                _resampler.SetFilterParms(0.693f, 0.707f);
                _resampler.SetFeedMode(true);
                _resampler.SetRates(format.SampleRate, OutputSampleRate);
            }

            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += OnStopped;
            LogOpened(Name, format.SampleRate, format.Channels, format.BitsPerSample, format.Encoding);
        }
        catch
        {
            _device.Dispose();
            throw;
        }
    }

    public AudioSourceRequest Request { get; }

    public string Name { get; }

    /// <summary>Two seconds of 48 kHz stereo; the mixer keeps it far emptier.</summary>
    public AudioRingBuffer Buffer { get; } = new(OutputSampleRate * OutputChannels * 2);

    /// <summary>Peak level of the most recent packet, 0 to 1, before the volume is applied.</summary>
    public float Peak { get; private set; }

    /// <summary>Set when the device was unplugged or failed; the source then produces silence.</summary>
    public Exception? Failure { get; private set; }

    public void Start() => _capture.StartRecording();

    public void Stop()
    {
        if (_capture.CaptureState is CaptureState.Capturing or CaptureState.Starting)
        {
            _capture.StopRecording();
        }
    }

    public void Dispose()
    {
        _capture.DataAvailable -= OnData;
        _capture.RecordingStopped -= OnStopped;
        _capture.Dispose();
        _device.Dispose();
    }

    private void OnData(ReadOnlySpan<byte> bytes, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        int samples = _read.SampleCount(bytes);
        if (samples == 0)
        {
            return;
        }

        EnsureCapacity(ref _floats, samples);
        if ((flags & AudioClientBufferFlags.Silent) != 0)
        {
            Array.Clear(_floats, 0, samples);
        }
        else
        {
            _read.Read(bytes, _floats);
        }

        var input = _floats.AsSpan(0, samples);

        int frames = samples / _inputChannels;
        EnsureCapacity(ref _stereo, frames * OutputChannels);
        int stereoSamples = AudioMath.ToStereo(input, _inputChannels, _stereo);
        var stereo = _stereo.AsSpan(0, stereoSamples);
        Peak = AudioMath.Peak(stereo);

        if (_resampler is null)
        {
            Buffer.Write(stereo);
            return;
        }

        int inFrames = stereoSamples / OutputChannels;
        _resampler.ResamplePrepare(inFrames, OutputChannels, out var inBuffer);
        stereo.CopyTo(inBuffer);
        int maxOut = (inFrames * OutputSampleRate / Math.Max(1, _capture.WaveFormat.SampleRate)) + 64;
        EnsureCapacity(ref _resampled, maxOut * OutputChannels);
        int outFrames = _resampler.ResampleOut(_resampled, inFrames, maxOut, OutputChannels);
        Buffer.Write(_resampled.AsSpan(0, outFrames * OutputChannels));
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            Failure = e.Exception;
            LogDeviceFailed(e.Exception, Name);
        }
    }

    private static void EnsureCapacity(ref float[] buffer, int size)
    {
        if (buffer.Length < size)
        {
            buffer = new float[size * 2];
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Audio source {Name}: {Rate} Hz, {Channels} ch, {Bits} bit {Encoding}")]
    private partial void LogOpened(string name, int rate, int channels, int bits, WaveFormatEncoding encoding);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Audio device {Name} stopped; recording continues with silence for it")]
    private partial void LogDeviceFailed(Exception exception, string name);

    /// <summary>Decodes a WASAPI packet into float samples for the device's format.</summary>
    private sealed class SampleReader
    {
        private readonly int _bytesPerSample;
        private readonly Func<ReadOnlySpan<byte>, int, float> _decode;

        private SampleReader(int bytesPerSample, Func<ReadOnlySpan<byte>, int, float> decode)
        {
            _bytesPerSample = bytesPerSample;
            _decode = decode;
        }

        public static SampleReader For(WaveFormat format)
        {
            bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                || (format is WaveFormatExtensible ext && ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
            return (isFloat, format.BitsPerSample) switch
            {
                (true, 32) => new(4, static (b, i) => BitConverter.ToSingle(b.Slice(i * 4, 4))),
                (false, 16) => new(2, static (b, i) => BitConverter.ToInt16(b.Slice(i * 2, 2)) / 32768f),
                (false, 24) => new(3, static (b, i) => ((b[(i * 3) + 2] << 24) | (b[(i * 3) + 1] << 16) | (b[i * 3] << 8)) / 2147483648f),
                (false, 32) => new(4, static (b, i) => BitConverter.ToInt32(b.Slice(i * 4, 4)) / 2147483648f),
                _ => throw new NotSupportedException($"Audio format {format} is not supported."),
            };
        }

        public int SampleCount(ReadOnlySpan<byte> bytes) => bytes.Length / _bytesPerSample;

        public void Read(ReadOnlySpan<byte> bytes, Span<float> destination)
        {
            int n = SampleCount(bytes);
            for (int i = 0; i < n; i++)
            {
                destination[i] = _decode(bytes, i);
            }
        }
    }
}
