using DTechCaptureStudio.Core.Capture;

namespace DTechCaptureStudio.Tests.Unit;

public class ScreenRectTests
{
    [Fact]
    public void Intersect_of_overlapping_rects_is_the_shared_area()
    {
        var a = new ScreenRect(0, 0, 100, 100);
        var b = new ScreenRect(50, 60, 100, 100);

        Assert.Equal(new ScreenRect(50, 60, 50, 40), a.Intersect(b));
    }

    [Fact]
    public void Intersect_of_disjoint_rects_is_empty()
    {
        var a = new ScreenRect(0, 0, 100, 100);
        var b = new ScreenRect(200, 0, 50, 50);

        Assert.True(a.Intersect(b).IsEmpty);
    }

    [Fact]
    public void Union_covers_monitors_left_of_and_above_the_primary()
    {
        var primary = new ScreenRect(0, 0, 1920, 1080);
        var left = new ScreenRect(-2560, -360, 2560, 1440);

        var union = primary.Union(left);

        Assert.Equal(ScreenRect.FromEdges(-2560, -360, 1920, 1080), union);
        Assert.True(union.Contains(primary));
        Assert.True(union.Contains(left));
    }

    [Fact]
    public void Offset_moves_without_resizing()
    {
        Assert.Equal(new ScreenRect(15, -5, 10, 20), new ScreenRect(5, 5, 10, 20).Offset(10, -10));
    }
}
