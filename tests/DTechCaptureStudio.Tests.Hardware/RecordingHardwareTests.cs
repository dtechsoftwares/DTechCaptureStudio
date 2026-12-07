using DTechCaptureStudio.Capture;
using DTechCaptureStudio.Capture.Discovery;
using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using DTechCaptureStudio.Recording;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Hardware;

/// <summary>Records real MP4 files. Set DTECH_HARDWARE_TESTS=1 on a Windows PC with a signed-in desktop.</summary>
public sealed class RecordingHardwareTests : IDisposable
{
    private readonly GraphicsDevice _graphics = new(NullLogger<GraphicsDevice>.Instance);
    private readonly string _folder = Directory.CreateTempSubdirectory("dtech-rec-").FullName;

    [Theory]
    [InlineData(VideoCodec.H264, 30, false)]
    [InlineData(VideoCodec.H264, 60, false)]
    [InlineData(VideoCodec.Hevc, 30, false)]
    [InlineData(VideoCodec.H264, 30, true)]
    public async Task Three_second_recording_produces_a_finalized_mp4(VideoCodec codec, int fps, bool withSystemAudio)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DTECH_HARDWARE_TESTS") == "1", "Set DTECH_HARDWARE_TESTS=1.");
        Assert.SkipWhen(codec == VideoCodec.Hevc && !EncoderCatalog.HasHardwareEncoder(VideoCodec.Hevc), "No HEVC encoder on this PC.");

        var monitor = new MonitorService().GetMonitors().First(m => m.IsPrimary);
        var factory = new CaptureSourceFactory(_graphics, new PerformanceCounterClock(), NullLoggerFactory.Instance);
        var source = factory.Create(new MonitorCaptureTarget(monitor), new CaptureOptions());
        string path = Path.Combine(_folder, $"test-{codec}-{fps}-{withSystemAudio}.mp4");
        await using var session = new RecordingSession(
            source, _graphics, new PerformanceCounterClock(),
            size => new RecordingPlan(
                VideoEncoderSettings.FromPreset(RecordingQualityPresets.HighQuality, ResolutionPreset.FullHd1080.Resolve(size).MakeEven(), fps, codec),
                path),
            NullLoggerFactory.Instance,
            withSystemAudio ? new AudioRequest([new AudioSourceRequest(AudioDeviceKind.Output, null, 1.0)], 192) : null);

        await session.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        var reason = await session.StopAsync();
        var progress = session.GetProgress();

        Assert.Equal(RecordingStopReason.UserStopped, reason);
        Assert.Equal(RecordingState.Completed, session.State);
        Assert.True(new FileInfo(path).Length > 10_000);
        Assert.InRange(progress.Duration.TotalSeconds, 2.5, 3.5);
        Assert.InRange(progress.FramesWritten, fps * 2.5, fps * 3.5);
        Assert.Equal(withSystemAudio, session.HasAudio);

        // The finished file must be readable by Windows, as the library and player rely on that.
        var info = VideoFileReader.Probe(path);
        Assert.InRange(info.Duration.TotalSeconds, 2.5, 3.6);
        Assert.Equal(session.Settings!.OutputSize.Width, info.Width);
        Assert.Equal(session.Settings.OutputSize.Height, info.Height);
        Assert.Equal(codec == VideoCodec.Hevc ? "HEVC" : "H.264", info.VideoCodec);
        Assert.Equal(withSystemAudio ? "AAC" : null, info.AudioCodec);
        var frame = VideoFileReader.ReadFrame(path, TimeSpan.FromSeconds(1), 320);
        Assert.NotNull(frame);
        Assert.Equal(320, frame.Width);
        Assert.Contains(frame.Pixels.Where((_, i) => i % 4 != 3), b => b != 0);
    }

    public void Dispose()
    {
        _graphics.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
