using DTechCaptureStudio.Platform.Windows.Media;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Encoding;

/// <summary>
/// Encodes NV12 GPU textures to an MP4 file with the Media Foundation sink writer. The sink writer is given the
/// app's D3D11 device, so a hardware encoder (NVENC, Quick Sync, AMF) reads the textures directly; when none is
/// available Windows' software encoder is used instead. Call from one thread.
/// </summary>
public sealed partial class Mp4VideoWriter : IDisposable
{
    // Encoders hold submitted textures asynchronously; with throttling on the sink writer keeps far fewer in flight.
    private const int RingSize = 16;

    private readonly ILogger _logger;
    private readonly IDisposable _mfLease;
    private readonly IMFDXGIDeviceManager _deviceManager;
    private readonly IMFSinkWriter _writer;
    private readonly GpuVideoConverter _converter;
    private readonly ID3D11Texture2D[] _ring;
    private readonly long _frameDuration;
    private int _ringIndex;
    private readonly Lock _writeGate = new();
    private int _streamIndex;
    private int _audioStreamIndex = -1;
    private bool _finalized;

    public Mp4VideoWriter(GraphicsDevice graphics, string filePath, VideoEncoderSettings settings, ILogger logger, AudioTrackSettings? audio = null, bool fragmented = false)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        _logger = logger;
        Settings = settings;
        FilePath = filePath;
        _frameDuration = TimeSpan.TicksPerSecond / settings.FramesPerSecond;
        _mfLease = MediaFoundationRuntime.Acquire();

        try
        {
            _deviceManager = MediaFactory.MFCreateDXGIDeviceManager();
            _deviceManager.ResetDevice(graphics.Device).CheckError();

            using var attributes = MediaFactory.MFCreateAttributes(4);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u);
            attributes.Set(SinkWriterAttributeKeys.D3DManager, _deviceManager);
            // Fragmented MP4 writes self-contained fragments, so a crash loses only the last one.
            attributes.Set(TranscodeAttributeKeys.TranscodeContainertype, fragmented ? TranscodeContainerTypeGuids.Fmpeg4 : TranscodeContainerTypeGuids.Mpeg4);
            _writer = MediaFactory.MFCreateSinkWriterFromURL(filePath, null, attributes);

            using (var output = CreateVideoType(settings, settings.Codec == VideoCodec.Hevc ? MediaGuids.Hevc : MediaGuids.H264))
            {
                output.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)Math.Max(1, settings.BitrateKbps) * 1000u);
                _streamIndex = _writer.AddStream(output);
            }

            using (var input = CreateVideoType(settings, MediaGuids.Nv12))
            using (var encoding = CreateEncodingParameters(settings))
            {
                _writer.SetInputMediaType(_streamIndex, input, encoding);
            }

            if (audio is not null)
            {
                _audioStreamIndex = AddAudioStream(audio);
                Audio = audio;
            }

            _writer.BeginWriting();
            _converter = new GpuVideoConverter(graphics, settings.OutputSize, settings.FramesPerSecond);
            _ring = new ID3D11Texture2D[RingSize];
            for (int i = 0; i < RingSize; i++)
            {
                _ring[i] = _converter.CreateOutputTexture();
            }
        }
        catch
        {
            DisposeNative();
            throw;
        }

        LogOpened(filePath, settings.Codec, settings.OutputSize, settings.FramesPerSecond, settings.RateControl, settings.BitrateKbps);
    }

    public string FilePath { get; }

    public VideoEncoderSettings Settings { get; }

    /// <summary>Audio track format, or null for a video-only file.</summary>
    public AudioTrackSettings? Audio { get; }

    /// <summary>Frames handed to the encoder.</summary>
    public long FramesWritten { get; private set; }

    /// <summary>
    /// Converts <paramref name="source"/> and encodes it as frame <paramref name="frameIndex"/> of the constant-rate
    /// output, so its presentation time is exactly <c>frameIndex / fps</c>.
    /// </summary>
    public void WriteFrame(ID3D11Texture2D source, Resolution sourceSize, long frameIndex)
    {
        ObjectDisposedException.ThrowIf(_finalized, this);
        var target = _ring[_ringIndex];
        _ringIndex = (_ringIndex + 1) % RingSize;
        _converter.Convert(source, sourceSize, target);

        using var buffer = MediaFactory.MFCreateDXGISurfaceBuffer(MediaGuids.ID3D11Texture2D, target, 0, false);
        using (var buffer2D = buffer.QueryInterface<IMF2DBuffer>())
        {
            buffer.CurrentLength = buffer2D.ContiguousLength;
        }

        using var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = frameIndex * TimeSpan.TicksPerSecond / Settings.FramesPerSecond;
        sample.SampleDuration = _frameDuration;
        lock (_writeGate)
        {
            _writer.WriteSample(_streamIndex, sample);
        }

        FramesWritten++;
    }

    /// <summary>
    /// Encodes interleaved 16-bit PCM starting at sample frame <paramref name="frameIndex"/> of the audio track.
    /// Safe to call from the audio thread while video is written from another.
    /// </summary>
    public unsafe void WriteAudio(ReadOnlySpan<short> samples, long frameIndex)
    {
        if (Audio is not { } audio || samples.IsEmpty)
        {
            return;
        }

        int bytes = samples.Length * sizeof(short);
        using var buffer = MediaFactory.MFCreateMemoryBuffer(bytes);
        buffer.Lock(out nint data, out _, out _);
        try
        {
            samples.CopyTo(new Span<short>((void*)data, samples.Length));
        }
        finally
        {
            buffer.Unlock();
        }

        buffer.CurrentLength = bytes;
        using var sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        int frames = samples.Length / audio.Channels;
        sample.SampleTime = frameIndex * TimeSpan.TicksPerSecond / audio.SampleRate;
        sample.SampleDuration = (long)frames * TimeSpan.TicksPerSecond / audio.SampleRate;
        lock (_writeGate)
        {
            ObjectDisposedException.ThrowIf(_finalized, this);
            _writer.WriteSample(_audioStreamIndex, sample);
        }
    }

    /// <summary>Flushes the encoder and writes the MP4 index. The file is only playable after this succeeds.</summary>
    public void Finish()
    {
        if (_finalized)
        {
            return;
        }

        lock (_writeGate)
        {
            _finalized = true;
            _writer.Finalize();
        }

        LogFinished(FilePath, FramesWritten);
    }

    public void Dispose() => DisposeNative();

    private static IMFMediaType CreateVideoType(VideoEncoderSettings settings, Guid subtype)
    {
        var type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        type.Set(MediaTypeAttributeKeys.Subtype, subtype);
        type.Set(MediaTypeAttributeKeys.FrameSize, MediaGuids.Pack(settings.OutputSize.Width, settings.OutputSize.Height));
        type.Set(MediaTypeAttributeKeys.FrameRate, MediaGuids.Pack(settings.FramesPerSecond, 1));
        type.Set(MediaTypeAttributeKeys.PixelAspectRatio, MediaGuids.Pack(1, 1));
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        return type;
    }

    private int AddAudioStream(AudioTrackSettings audio)
    {
        using var output = MediaFactory.MFCreateMediaType();
        output.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        output.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Aac);
        output.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
        output.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)audio.SampleRate);
        output.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)audio.Channels);
        output.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)(audio.BitrateKbps * 1000 / 8));
        int index = _writer.AddStream(output);

        using var input = MediaFactory.MFCreateMediaType();
        input.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        input.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Pcm);
        input.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
        input.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)audio.SampleRate);
        input.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)audio.Channels);
        input.Set(MediaTypeAttributeKeys.AudioBlockAlignment, (uint)(audio.Channels * 2));
        input.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)(audio.SampleRate * audio.Channels * 2));
        _writer.SetInputMediaType(index, input, null);
        return index;
    }

    private static IMFAttributes CreateEncodingParameters(VideoEncoderSettings settings)
    {
        var attributes = MediaFactory.MFCreateAttributes(5);
        switch (settings.RateControl)
        {
            case RateControlMode.ConstantBitrate:
                attributes.Set(MediaGuids.RateControlMode, MediaGuids.RateControlCbr);
                attributes.Set(MediaGuids.MeanBitRate, (uint)settings.BitrateKbps * 1000u);
                break;
            case RateControlMode.VariableBitrate:
                attributes.Set(MediaGuids.RateControlMode, MediaGuids.RateControlPeakConstrainedVbr);
                attributes.Set(MediaGuids.MeanBitRate, (uint)settings.BitrateKbps * 1000u);
                attributes.Set(MediaGuids.MaxBitRate, (uint)settings.BitrateKbps * 1500u);
                break;
            case RateControlMode.ConstantQuality:
                attributes.Set(MediaGuids.RateControlMode, MediaGuids.RateControlQuality);
                attributes.Set(MediaGuids.Quality, (uint)settings.QualityLevel);
                break;
            default:
                throw new NotSupportedException($"{settings.RateControl} is not supported by Media Foundation encoders.");
        }

        attributes.Set(MediaGuids.GopSize, (uint)(settings.FramesPerSecond * settings.KeyframeIntervalSeconds));
        attributes.Set(MediaGuids.QualityVsSpeed, 50u);
        return attributes;
    }

    private void DisposeNative()
    {
        if (_ring is not null)
        {
            foreach (var texture in _ring)
            {
                texture?.Dispose();
            }
        }

        _converter?.Dispose();
        _writer?.Dispose();
        _deviceManager?.Dispose();
        _mfLease.Dispose();
    }

    /// <summary>AAC track format: 16-bit PCM in, AAC-LC out.</summary>
    public sealed record AudioTrackSettings(int SampleRate, int Channels, int BitrateKbps);

    [LoggerMessage(Level = LogLevel.Information, Message = "Encoding {Path}: {Codec} {Size} at {Fps} fps, {RateControl}, {BitrateKbps} kbps")]
    private partial void LogOpened(string path, VideoCodec codec, Resolution size, int fps, RateControlMode rateControl, int bitrateKbps);

    [LoggerMessage(Level = LogLevel.Information, Message = "Finished {Path}: {Frames} frames")]
    private partial void LogFinished(string path, long frames);
}
