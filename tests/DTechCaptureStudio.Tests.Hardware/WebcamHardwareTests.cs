using DTechCaptureStudio.Capture.Webcam;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Hardware;

/// <summary>Opens the first camera and waits for a frame. Skips when no camera is connected.</summary>
public sealed class WebcamHardwareTests
{
    [Fact]
    public async Task First_camera_delivers_a_frame()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DTECH_HARDWARE_TESTS") == "1",
            "Set DTECH_HARDWARE_TESTS=1 to run camera tests.");
        var cameras = WebcamSource.ListCameras();
        Assert.SkipWhen(cameras.Count == 0, "No camera is connected.");

        using var source = WebcamSource.Open(cameras[0].Id, NullLogger.Instance);
        var frame = new TaskCompletionSource<WebcamFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        source.FrameArrived += (_, f) => frame.TrySetResult(f);
        source.Failed += (_, e) => frame.TrySetException(e);
        source.Start();

        var first = await frame.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(source.Width, first.Width);
        Assert.Equal(source.Height, first.Height);
        Assert.Equal(first.Width * first.Height * 4, first.Pixels.Length);
    }
}
