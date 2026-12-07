using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Core.Editing;

/// <summary>A named combination of export choices. A null size or rate keeps the source's.</summary>
public sealed record ExportPreset(string Name, Resolution? Size, int? FramesPerSecond, RecordingQualityPreset Quality, VideoCodec Codec)
{
    public static ExportPreset Original { get; } = new("Same as the recording", null, null, RecordingQualityPresets.VeryHighQuality, VideoCodec.H264);

    public static ExportPreset Web1080 { get; } = new("Web and YouTube 1080p", Resolution.FullHd1080, null, RecordingQualityPresets.HighQuality, VideoCodec.H264);

    public static ExportPreset Small720 { get; } = new("Small file 720p 30 fps", Resolution.Hd720, 30, RecordingQualityPresets.Standard, VideoCodec.H264);

    public static ExportPreset Uhd4K { get; } = new("4K HEVC", Resolution.Uhd2160, null, RecordingQualityPresets.Professional, VideoCodec.Hevc);

    public static IReadOnlyList<ExportPreset> All { get; } = [Original, Web1080, Small720, Uhd4K];

    public override string ToString() => Name;

    /// <summary>
    /// Fits the preset size to the picture's aspect ratio, never upscaling: 1080p of a 4:3 source is 1440 × 1080,
    /// and a 1280 × 720 source stays 1280 × 720. Sizes are even.
    /// </summary>
    public static Resolution FitSize(Resolution picture, Resolution? limit)
    {
        if (limit is not { } max || (picture.Width <= max.Width && picture.Height <= max.Height))
        {
            return picture.MakeEven();
        }

        double scale = Math.Min(max.Width / (double)picture.Width, max.Height / (double)picture.Height);
        return new Resolution(Math.Max(16, (int)Math.Round(picture.Width * scale)), Math.Max(16, (int)Math.Round(picture.Height * scale))).MakeEven();
    }
}
