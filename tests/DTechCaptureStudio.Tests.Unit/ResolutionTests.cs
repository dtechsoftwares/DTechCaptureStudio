using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class ResolutionTests
{
    [Fact]
    public void FitWithin_never_upscales_a_smaller_source()
    {
        var source = Resolution.FullHd1080;

        var result = source.FitWithin(Resolution.Uhd2160);

        Assert.Equal(Resolution.FullHd1080, result);
    }

    [Fact]
    public void FitWithin_downscales_4k_to_1080p_exactly()
    {
        Assert.Equal(Resolution.FullHd1080, Resolution.Uhd2160.FitWithin(Resolution.FullHd1080));
    }

    [Fact]
    public void FitWithin_keeps_aspect_ratio_for_ultrawide_source()
    {
        var ultrawide = new Resolution(3440, 1440);

        var result = ultrawide.FitWithin(Resolution.FullHd1080);

        Assert.Equal(1920, result.Width);
        Assert.Equal(802, result.Height); // 1440 * (1920 / 3440) = 803.7, floored then made even
        Assert.Equal(0, result.Width % 2);
        Assert.Equal(0, result.Height % 2);
    }

    [Fact]
    public void FitWithin_keeps_portrait_monitor_upright()
    {
        var portrait = new Resolution(1440, 2560);

        var result = portrait.FitWithin(Resolution.FullHd1080);

        Assert.Equal(new Resolution(606, 1080), result);
    }

    [Theory]
    [InlineData(1366, 768, 1366, 768)]
    [InlineData(1367, 769, 1366, 768)]
    [InlineData(1, 1, 2, 2)]
    public void MakeEven_rounds_down_to_even_with_minimum_two(int w, int h, int expectedW, int expectedH)
    {
        Assert.Equal(new Resolution(expectedW, expectedH), new Resolution(w, h).MakeEven());
    }

    [Fact]
    public void FitWithin_rejects_invalid_target()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Resolution.FullHd1080.FitWithin(new Resolution(0, 1080)));
    }

    [Fact]
    public void FitWithin_rejects_invalid_source()
    {
        Assert.Throws<InvalidOperationException>(() => new Resolution(-1, 1080).FitWithin(Resolution.FullHd1080));
    }

    [Fact]
    public void Native_preset_keeps_source_size()
    {
        Assert.Equal(new Resolution(2560, 1600), ResolutionPreset.Native.Resolve(new Resolution(2560, 1600)));
    }

    [Fact]
    public void Custom_preset_is_made_even_and_validated()
    {
        var preset = ResolutionPreset.CreateCustom(new Resolution(1001, 701));

        Assert.Equal(new Resolution(1000, 700), preset.MaxSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => ResolutionPreset.CreateCustom(new Resolution(0, 10)));
    }

    [Fact]
    public void BuiltIn_presets_cover_spec_list_in_order()
    {
        Assert.Equal(["native", "720p", "1080p", "1440p", "2160p"], ResolutionPreset.BuiltIn.Select(p => p.Id));
    }
}
