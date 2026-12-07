using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class RegionMathTests
{
    private static readonly ScreenRect Primary = new(0, 0, 1920, 1080);
    private static readonly ScreenRect Right = new(1920, 0, 2560, 1440);

    private static DisplayMonitor Monitor(string id, ScreenRect bounds, bool primary = false) =>
        new(id, 1, id, bounds, bounds, primary, 60, 1.0, DisplayRotation.None);

    [Fact]
    public void NormalizeForMonitor_returns_monitor_relative_even_size()
    {
        var region = RegionMath.NormalizeForMonitor(new ScreenRect(2000, 100, 801, 455), Right);

        Assert.Equal(new ScreenRect(80, 100, 800, 454), region);
    }

    [Fact]
    public void NormalizeForMonitor_clips_to_the_monitor()
    {
        var region = RegionMath.NormalizeForMonitor(new ScreenRect(1800, 0, 400, 300), Primary);

        Assert.Equal(new ScreenRect(1800, 0, 120, 300), region);
    }

    [Fact]
    public void NormalizeForMonitor_rejects_regions_below_the_minimum()
    {
        Assert.Null(RegionMath.NormalizeForMonitor(new ScreenRect(10, 10, 63, 200), Primary));
        Assert.Null(RegionMath.NormalizeForMonitor(new ScreenRect(5000, 10, 300, 200), Primary));
    }

    [Fact]
    public void FindBestMonitor_picks_the_monitor_with_most_of_the_region()
    {
        var monitors = new[] { Monitor("a", Primary, primary: true), Monitor("b", Right) };

        var best = RegionMath.FindBestMonitor(new ScreenRect(1800, 0, 400, 300), monitors);

        Assert.Equal("b", best?.Id);
    }

    [Fact]
    public void FindBestMonitor_returns_null_when_off_every_monitor()
    {
        Assert.Null(RegionMath.FindBestMonitor(new ScreenRect(-500, -500, 100, 100), [Monitor("a", Primary)]));
    }

    [Fact]
    public void CenterPreset_centres_relative_to_the_monitor()
    {
        Assert.Equal(new ScreenRect(320, 180, 1280, 720), RegionMath.CenterPreset(Resolution.Hd720, Primary));
        Assert.Equal(new ScreenRect(640, 180, 1280, 720), RegionMath.CenterPreset(Resolution.Hd720, Right with { Height = 1080 }));
    }

    [Fact]
    public void CenterPreset_shrinks_to_a_smaller_monitor()
    {
        var small = new ScreenRect(0, 0, 1366, 768);

        Assert.Equal(new ScreenRect(0, 0, 1366, 768), RegionMath.CenterPreset(Resolution.FullHd1080, small));
    }
}
