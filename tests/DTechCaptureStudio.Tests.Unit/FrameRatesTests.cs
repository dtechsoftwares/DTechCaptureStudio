using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class FrameRatesTests
{
    [Fact]
    public void Sixty_hertz_display_does_not_offer_90_or_120()
    {
        Assert.Equal([15, 24, 25, 30, 50, 60], FrameRates.SupportedFor(60));
    }

    [Fact]
    public void Fractional_119_hertz_mode_still_offers_120()
    {
        Assert.Contains(120, FrameRates.SupportedFor(119));
    }

    [Fact]
    public void High_refresh_display_offers_everything()
    {
        Assert.Equal(FrameRates.Standard, FrameRates.SupportedFor(144));
    }

    [Fact]
    public void Invalid_refresh_rate_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FrameRates.SupportedFor(0));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(240, true)]
    [InlineData(241, false)]
    public void Custom_frame_rate_bounds(int fps, bool valid)
    {
        Assert.Equal(valid, FrameRates.IsValidCustom(fps));
    }
}
