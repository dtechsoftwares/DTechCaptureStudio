using DTechCaptureStudio.Capture;
using DTechCaptureStudio.Capture.Discovery;
using DTechCaptureStudio.Capture.Gpu;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Hardware;

/// <summary>
/// Runs real capture on the primary monitor. Set DTECH_HARDWARE_TESTS=1 on a Windows PC with a signed-in desktop.
/// </summary>
public sealed class CaptureHardwareTests : IDisposable
{
    private readonly GraphicsDevice _graphics = new(NullLogger<GraphicsDevice>.Instance);

    private static void RequireHardware() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DTECH_HARDWARE_TESTS") == "1",
            "Set DTECH_HARDWARE_TESTS=1 to run capture tests on a real desktop.");

    [Theory]
    [InlineData(CaptureBackend.WindowsGraphicsCapture)]
    [InlineData(CaptureBackend.DesktopDuplication)]
    public async Task Primary_monitor_delivers_frames_with_real_pixels(CaptureBackend backend)
    {
        RequireHardware();
        var monitor = new MonitorService().GetMonitors().First(m => m.IsPrimary);
        var factory = new CaptureSourceFactory(_graphics, new PerformanceCounterClock(), NullLoggerFactory.Instance);
        await using var source = factory.Create(new MonitorCaptureTarget(monitor), new CaptureOptions(backend));

        await source.StartAsync(TestContext.Current.CancellationToken);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        using var frame = await source.Frames.ReadAsync(cts.Token);
        using var readback = new FrameReadback(_graphics);
        var pixels = readback.Read(frame);

        Assert.Equal(monitor.Bounds.Width & ~1, pixels.Width);
        Assert.Equal(monitor.Bounds.Height & ~1, pixels.Height);
        Assert.Contains(pixels.Pixels, b => b != 0);
    }

    [Fact]
    public async Task Region_capture_is_cropped_to_the_region()
    {
        RequireHardware();
        var monitor = new MonitorService().GetMonitors().First(m => m.IsPrimary);
        var region = new ScreenRect(100, 100, 640, 360);
        var factory = new CaptureSourceFactory(_graphics, new PerformanceCounterClock(), NullLoggerFactory.Instance);
        await using var source = factory.Create(new RegionCaptureTarget(monitor, region), new CaptureOptions());

        await source.StartAsync(TestContext.Current.CancellationToken);
        using var frame = await source.Frames.ReadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(640, frame.Size.Width);
        Assert.Equal(360, frame.Size.Height);
    }

    [Fact]
    public void Monitors_are_listed_with_primary_first()
    {
        RequireHardware();
        var monitors = new MonitorService().GetMonitors();

        Assert.NotEmpty(monitors);
        Assert.True(monitors[0].IsPrimary);
        Assert.All(monitors, m => Assert.True(m.Bounds.Width > 0 && m.RefreshRateHz >= 0));
    }

    public void Dispose() => _graphics.Dispose();
}
