using DTechCaptureStudio.Core.Settings;

namespace DTechCaptureStudio.Tests.Unit;

public class OverlayAndScreenshotSettingsTests
{
    [Fact]
    public void Defaults_are_sensible()
    {
        var s = new AppSettings();
        Assert.Equal(ScreenshotFormat.Png, s.Screenshots.Format);
        Assert.True(s.Screenshots.CopyToClipboard);
        Assert.Equal(0, s.Screenshots.DelaySeconds);
        Assert.True(s.Overlays.ShowClicks);
        Assert.False(s.Overlays.HighlightCursor);
        Assert.Equal(WebcamShape.Circle, s.Overlays.WebcamShape);
        Assert.InRange(s.Overlays.WebcamSize, OverlaySettings.MinWebcamSize, OverlaySettings.MaxWebcamSize);
    }

    [Fact]
    public void Normalize_repairs_out_of_range_values()
    {
        var s = new AppSettings
        {
            Screenshots = new ScreenshotSettings { Format = (ScreenshotFormat)42, DelaySeconds = 99 },
            Overlays = new OverlaySettings { WebcamShape = (WebcamShape)7, WebcamSize = 5000 },
        }.Normalize();

        Assert.Equal(ScreenshotFormat.Png, s.Screenshots.Format);
        Assert.Equal(ScreenshotSettings.MaxDelaySeconds, s.Screenshots.DelaySeconds);
        Assert.Equal(WebcamShape.Circle, s.Overlays.WebcamShape);
        Assert.Equal(OverlaySettings.MaxWebcamSize, s.Overlays.WebcamSize);
    }

    [Fact]
    public void Normalize_restores_missing_sections()
    {
        var s = new AppSettings { Screenshots = null!, Overlays = null!, Shortcuts = null! }.Normalize();
        Assert.NotNull(s.Screenshots);
        Assert.NotNull(s.Overlays);
        Assert.Equal("Ctrl+Shift+R", s.Shortcuts.StartStopRecording);
    }

    [Fact]
    public void Negative_delay_becomes_zero_and_small_webcam_is_raised()
    {
        var s = new AppSettings
        {
            Screenshots = new ScreenshotSettings { DelaySeconds = -3 },
            Overlays = new OverlaySettings { WebcamSize = 10 },
        }.Normalize();
        Assert.Equal(0, s.Screenshots.DelaySeconds);
        Assert.Equal(OverlaySettings.MinWebcamSize, s.Overlays.WebcamSize);
    }
}
