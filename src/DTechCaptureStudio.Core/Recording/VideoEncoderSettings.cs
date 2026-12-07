namespace DTechCaptureStudio.Core.Recording;

/// <summary>Everything the video encoder needs to know, resolved from the user's choices.</summary>
/// <param name="OutputSize">Encoded frame size; even width and height.</param>
/// <param name="FramesPerSecond">Constant output frame rate.</param>
/// <param name="Codec">H.264 or HEVC.</param>
/// <param name="RateControl">Bitrate or quality targeting.</param>
/// <param name="BitrateKbps">Target (or for constant quality, ceiling hint) bitrate.</param>
/// <param name="QualityLevel">0 to 100, used with constant quality.</param>
/// <param name="KeyframeIntervalSeconds">Seconds between keyframes, for seeking and editing.</param>
public sealed record VideoEncoderSettings(
    Resolution OutputSize,
    int FramesPerSecond,
    VideoCodec Codec,
    RateControlMode RateControl,
    int BitrateKbps,
    int QualityLevel,
    int KeyframeIntervalSeconds)
{
    /// <summary>Builds settings from a quality preset, estimating the bitrate for the output size and rate.</summary>
    public static VideoEncoderSettings FromPreset(RecordingQualityPreset preset, Resolution outputSize, int framesPerSecond, VideoCodec codec)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (preset.RateControl == RateControlMode.Lossless)
        {
            throw new NotSupportedException("Lossless recording needs the FFmpeg encoder, which is not installed yet. Choose another quality preset.");
        }

        var size = outputSize.MakeEven();
        return new VideoEncoderSettings(
            size, framesPerSecond, codec, preset.RateControl,
            preset.EstimateBitrateKbps(size, framesPerSecond),
            preset.QualityLevel, Math.Max(1, preset.KeyframeIntervalSeconds));
    }

    /// <summary>Throws when a value is out of range for Media Foundation encoders.</summary>
    public void Validate()
    {
        if (!OutputSize.IsValid || OutputSize.Width % 2 != 0 || OutputSize.Height % 2 != 0)
        {
            throw new ArgumentException($"Output size {OutputSize} must be positive and even.");
        }

        if (FramesPerSecond is < 1 or > 240)
        {
            throw new ArgumentException($"Frame rate {FramesPerSecond} must be between 1 and 240.");
        }

        if (RateControl != RateControlMode.ConstantQuality && BitrateKbps <= 0)
        {
            throw new ArgumentException("Bitrate must be positive.");
        }

        if (QualityLevel is < 0 or > 100)
        {
            throw new ArgumentException("Quality must be between 0 and 100.");
        }
    }
}
