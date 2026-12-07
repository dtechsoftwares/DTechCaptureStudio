namespace DTechCaptureStudio.Core.Recording;

/// <summary>How the encoder spends bits.</summary>
public enum RateControlMode
{
    /// <summary>Constant bitrate: predictable file size, quality varies.</summary>
    ConstantBitrate,

    /// <summary>Variable bitrate around a target with a peak limit.</summary>
    VariableBitrate,

    /// <summary>Constant quality: quality fixed, file size varies.</summary>
    ConstantQuality,

    /// <summary>Mathematically lossless where the encoder supports it.</summary>
    Lossless,
}

/// <summary>
/// A named quality level. Bitrates are defined for 1080p at 30 fps and scaled to the actual
/// resolution and frame rate with <see cref="EstimateBitrateKbps"/>.
/// </summary>
public sealed record RecordingQualityPreset(
    string Id,
    string DisplayName,
    string Description,
    RateControlMode RateControl,
    int BaseBitrateKbps,
    int KeyframeIntervalSeconds,
    int QualityLevel = 0)
{
    private const double ReferencePixelRate = 1920d * 1080d * 30d;

    /// <summary>
    /// Bits per pixel do not need to grow linearly with resolution and frame rate, because larger and
    /// smoother frames compress better. An exponent of 0.75 on the pixel-rate ratio is a widely used
    /// rule of thumb; real results depend on content and are confirmed by the benchmark in Phase 3.
    /// </summary>
    private const double ScalingExponent = 0.75;

    /// <summary>
    /// Estimated average video bitrate for the given output, in kilobits per second. Used for the
    /// file-size estimate shown before and during recording. Returns 0 for lossless presets, whose
    /// size cannot be estimated meaningfully in advance.
    /// </summary>
    public int EstimateBitrateKbps(Resolution output, int framesPerSecond)
    {
        if (!output.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(output), output, "Output resolution must be positive.");
        }

        if (framesPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond), framesPerSecond, "Frame rate must be positive.");
        }

        if (RateControl == RateControlMode.Lossless)
        {
            return 0;
        }

        double ratio = output.PixelCount * (double)framesPerSecond / ReferencePixelRate;
        return (int)Math.Round(BaseBitrateKbps * Math.Pow(ratio, ScalingExponent));
    }

    /// <summary>Estimated file size in bytes for a recording of <paramref name="duration"/>, video plus audio.</summary>
    public long EstimateFileSizeBytes(Resolution output, int framesPerSecond, TimeSpan duration, int audioBitrateKbps = 192)
    {
        if (duration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "Duration cannot be negative.");
        }

        long totalKbps = EstimateBitrateKbps(output, framesPerSecond) + (long)Math.Max(0, audioBitrateKbps);
        return (long)(totalKbps * 1000 / 8 * duration.TotalSeconds);
    }
}

/// <summary>The built-in quality presets.</summary>
public static class RecordingQualityPresets
{
    public static readonly RecordingQualityPreset Standard = new(
        "standard", "Standard", "Small files for everyday recordings.", RateControlMode.VariableBitrate, 6_000, 2);

    public static readonly RecordingQualityPreset HighQuality = new(
        "high", "High Quality", "Sharp text and smooth motion. Recommended for most tutorials.", RateControlMode.VariableBitrate, 10_000, 2);

    public static readonly RecordingQualityPreset VeryHighQuality = new(
        "very-high", "Very High Quality", "For fast motion and fine detail.", RateControlMode.ConstantQuality, 16_000, 2, QualityLevel: 75);

    public static readonly RecordingQualityPreset Professional = new(
        "professional", "Professional", "Editing-grade quality with large files.", RateControlMode.ConstantQuality, 30_000, 1, QualityLevel: 90);

    public static readonly RecordingQualityPreset Lossless = new(
        "lossless", "Lossless", "No quality loss. Very large files; needs a fast drive. Requires the FFmpeg encoder, which is not installed yet.", RateControlMode.Lossless, 0, 1);

    /// <summary>All presets in display order.</summary>
    public static IReadOnlyList<RecordingQualityPreset> All { get; } = [Standard, HighQuality, VeryHighQuality, Professional, Lossless];

    /// <summary>Finds a preset by id (case-insensitive), or null.</summary>
    public static RecordingQualityPreset? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
}
