using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class VideoEncoderSettingsTests
{
    [Fact]
    public void FromPreset_uses_the_preset_bitrate_estimate_and_keyframe_interval()
    {
        var preset = RecordingQualityPresets.HighQuality;

        var settings = VideoEncoderSettings.FromPreset(preset, Resolution.FullHd1080, 30, VideoCodec.H264);

        Assert.Equal(preset.EstimateBitrateKbps(Resolution.FullHd1080, 30), settings.BitrateKbps);
        Assert.Equal(RateControlMode.VariableBitrate, settings.RateControl);
        Assert.Equal(2, settings.KeyframeIntervalSeconds);
        settings.Validate();
    }

    [Fact]
    public void FromPreset_makes_odd_sizes_even()
    {
        var settings = VideoEncoderSettings.FromPreset(RecordingQualityPresets.Standard, new Resolution(1365, 767), 60, VideoCodec.Hevc);

        Assert.Equal(new Resolution(1364, 766), settings.OutputSize);
    }

    [Fact]
    public void Constant_quality_presets_carry_a_quality_level()
    {
        var settings = VideoEncoderSettings.FromPreset(RecordingQualityPresets.Professional, Resolution.Uhd2160, 60, VideoCodec.H264);

        Assert.Equal(RateControlMode.ConstantQuality, settings.RateControl);
        Assert.Equal(90, settings.QualityLevel);
    }

    [Fact]
    public void Lossless_is_refused_until_an_encoder_supports_it()
    {
        Assert.Throws<NotSupportedException>(() =>
            VideoEncoderSettings.FromPreset(RecordingQualityPresets.Lossless, Resolution.FullHd1080, 30, VideoCodec.H264));
    }

    [Theory]
    [InlineData(1921, 1080, 30)]
    [InlineData(1920, 1080, 0)]
    [InlineData(1920, 1080, 241)]
    public void Validate_rejects_out_of_range_values(int width, int height, int fps)
    {
        var settings = new VideoEncoderSettings(new Resolution(width, height), fps, VideoCodec.H264, RateControlMode.ConstantBitrate, 8000, 0, 2);

        Assert.Throws<ArgumentException>(settings.Validate);
    }
}

public class VideoLayoutTests
{
    [Fact]
    public void Same_aspect_fills_the_frame()
    {
        Assert.Equal(new ScreenRect(0, 0, 1920, 1080), VideoLayout.Letterbox(Resolution.Uhd2160, Resolution.FullHd1080));
    }

    [Fact]
    public void Narrower_source_gets_side_bars()
    {
        var rect = VideoLayout.Letterbox(new Resolution(1440, 1080), Resolution.FullHd1080);

        Assert.Equal(new ScreenRect(240, 0, 1440, 1080), rect);
    }

    [Fact]
    public void Wider_source_gets_top_and_bottom_bars_with_even_edges()
    {
        var rect = VideoLayout.Letterbox(new Resolution(5120, 1440), Resolution.FullHd1080);

        Assert.Equal(1920, rect.Width);
        Assert.Equal(540, rect.Height);
        Assert.Equal(0, rect.X);
        Assert.Equal(270, rect.Y);
        Assert.True(rect.X % 2 == 0 && rect.Y % 2 == 0);
    }
}
