using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class RecordingQualityPresetTests
{
    [Fact]
    public void Reference_output_returns_base_bitrate()
    {
        var preset = RecordingQualityPresets.HighQuality;

        Assert.Equal(preset.BaseBitrateKbps, preset.EstimateBitrateKbps(Resolution.FullHd1080, 30));
    }

    [Fact]
    public void Bitrate_grows_with_pixel_rate_but_sublinearly()
    {
        var preset = RecordingQualityPresets.HighQuality;
        int at1080p30 = preset.EstimateBitrateKbps(Resolution.FullHd1080, 30);
        int at4k60 = preset.EstimateBitrateKbps(Resolution.Uhd2160, 60);

        // 4K60 is 8x the pixel rate of 1080p30; with exponent 0.75 the estimate is 8^0.75 = 4.76x.
        Assert.InRange(at4k60, (int)(at1080p30 * 4.7), (int)(at1080p30 * 4.8));
    }

    [Fact]
    public void Presets_increase_in_quality_order()
    {
        var lossy = RecordingQualityPresets.All.Where(p => p.RateControl != RateControlMode.Lossless).ToArray();
        var bitrates = lossy.Select(p => p.EstimateBitrateKbps(Resolution.FullHd1080, 60)).ToArray();

        Assert.Equal(bitrates.Order(), bitrates);
    }

    [Fact]
    public void Lossless_has_no_bitrate_estimate()
    {
        Assert.Equal(0, RecordingQualityPresets.Lossless.EstimateBitrateKbps(Resolution.Uhd2160, 60));
    }

    [Fact]
    public void File_size_estimate_includes_audio()
    {
        var preset = RecordingQualityPresets.Standard;

        long oneMinute = preset.EstimateFileSizeBytes(Resolution.FullHd1080, 30, TimeSpan.FromMinutes(1), audioBitrateKbps: 192);

        // (6000 + 192) kbit/s * 60 s / 8 = 46,440,000 bytes
        Assert.Equal(46_440_000, oneMinute);
    }

    [Fact]
    public void Invalid_inputs_are_rejected()
    {
        var preset = RecordingQualityPresets.Standard;

        Assert.Throws<ArgumentOutOfRangeException>(() => preset.EstimateBitrateKbps(new Resolution(0, 0), 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => preset.EstimateBitrateKbps(Resolution.FullHd1080, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => preset.EstimateFileSizeBytes(Resolution.FullHd1080, 30, TimeSpan.FromSeconds(-1)));
    }

    [Theory]
    [InlineData("high", "high")]
    [InlineData("HIGH", "high")]
    [InlineData("missing", null)]
    [InlineData(null, null)]
    public void Find_is_case_insensitive(string? id, string? expected)
    {
        Assert.Equal(expected, RecordingQualityPresets.Find(id)?.Id);
    }

    [Fact]
    public void Preset_ids_are_unique()
    {
        Assert.Equal(RecordingQualityPresets.All.Count, RecordingQualityPresets.All.Select(p => p.Id).Distinct().Count());
    }
}
