using DTechCaptureStudio.Capture;
using DTechCaptureStudio.Capture.Discovery;
using DTechCaptureStudio.Core.Audio;
using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Editing;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Editor;
using DTechCaptureStudio.Encoding;
using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using DTechCaptureStudio.Recording;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Hardware;

/// <summary>Records a short clip, then exports edited versions of it and checks the results with Media Foundation.</summary>
public sealed class ExportHardwareTests : IDisposable
{
    private readonly GraphicsDevice _graphics = new(NullLogger<GraphicsDevice>.Instance);
    private readonly string _folder = Directory.CreateTempSubdirectory("dtech-export-").FullName;

    private async Task<string> RecordAsync(double seconds)
    {
        var monitor = new MonitorService().GetMonitors().First(m => m.IsPrimary);
        var factory = new CaptureSourceFactory(_graphics, new PerformanceCounterClock(), NullLoggerFactory.Instance);
        string path = Path.Combine(_folder, "source.mp4");
        await using var session = new RecordingSession(
            factory.Create(new MonitorCaptureTarget(monitor), new CaptureOptions()), _graphics, new PerformanceCounterClock(),
            size => new RecordingPlan(
                VideoEncoderSettings.FromPreset(RecordingQualityPresets.HighQuality, ResolutionPreset.FullHd1080.Resolve(size).MakeEven(), 30, VideoCodec.H264),
                path),
            NullLoggerFactory.Instance,
            new AudioRequest([new AudioSourceRequest(AudioDeviceKind.Output, null, 1.0)], 192));
        await session.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(seconds), TestContext.Current.CancellationToken);
        await session.StopAsync();
        return path;
    }

    [Fact]
    public async Task Cut_crop_resize_and_stream_copy_exports_are_readable()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DTECH_HARDWARE_TESTS") == "1", "Set DTECH_HARDWARE_TESTS=1.");
        string source = await RecordAsync(6);
        var info = VideoFileReader.Probe(source);
        var exporter = new VideoExporter(_graphics, NullLogger<VideoExporter>.Instance);
        var ct = TestContext.Current.CancellationToken;

        // Keep 0–2 s and 4–6 s, crop the left half, scale to 640 wide, half volume.
        var timeline = new EditTimeline(info.Duration);
        timeline.Cut(new TimeRange(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)));
        var crop = new ScreenRect(0, 0, info.Width / 2 & ~1, info.Height & ~1);
        var plan = new ExportPlan(source, Path.Combine(_folder, "edited.mp4"), timeline.Segments.ToList(), crop,
            ExportPreset.FitSize(new Resolution(crop.Width, crop.Height), new Resolution(640, 640)), 30, VideoCodec.H264,
            RecordingQualityPresets.Standard, 0.5);
        double lastFraction = 0;
        var edited = await exporter.ExportAsync(plan, allowStreamCopy: false, new Progress<ExportProgress>(p => lastFraction = p.Fraction), ct);
        var editedInfo = VideoFileReader.Probe(edited.OutputPath);
        Assert.False(edited.StreamCopied);
        Assert.InRange(editedInfo.Duration.TotalSeconds, timeline.OutputDuration.TotalSeconds - 0.3, timeline.OutputDuration.TotalSeconds + 0.3);
        // 640x640 is a bounding box: a tall crop is limited by its height (for example 512x640 on a 1920x1200 screen).
        Assert.Equal(plan.OutputSize!.Value.Width, editedInfo.Width);
        Assert.Equal(plan.OutputSize!.Value.Height, editedInfo.Height);
        Assert.True(editedInfo.Width <= 640 && editedInfo.Height <= 640);
        Assert.Equal("AAC", editedInfo.AudioCodec);
        Assert.NotNull(VideoFileReader.ReadFrame(edited.OutputPath, TimeSpan.FromSeconds(1), 160));
        Assert.False(File.Exists(plan.OutputPath + ".partial"));

        // Trim only: stream copy.
        var trim = new EditTimeline(info.Duration);
        trim.TrimStart(TimeSpan.FromSeconds(1));
        var copyPlan = new ExportPlan(source, Path.Combine(_folder, "copy.mp4"), trim.Segments.ToList(), null, null, 30, VideoCodec.H264,
            RecordingQualityPresets.HighQuality);
        var copied = await exporter.ExportAsync(copyPlan, allowStreamCopy: true, null, ct);
        var copiedInfo = VideoFileReader.Probe(copied.OutputPath);
        Assert.True(copied.StreamCopied);
        Assert.Equal(info.Width, copiedInfo.Width);
        Assert.InRange(copiedInfo.Duration.TotalSeconds, trim.OutputDuration.TotalSeconds - 0.2, trim.OutputDuration.TotalSeconds + 2.2);
    }

    [Fact]
    public async Task Cancelled_export_leaves_no_file()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("DTECH_HARDWARE_TESTS") == "1", "Set DTECH_HARDWARE_TESTS=1.");
        string source = await RecordAsync(3);
        var info = VideoFileReader.Probe(source);
        var exporter = new VideoExporter(_graphics, NullLogger<VideoExporter>.Instance);
        string output = Path.Combine(_folder, "cancelled.mp4");
        using var cts = new CancellationTokenSource();
        var plan = new ExportPlan(source, output, [new TimeRange(TimeSpan.Zero, info.Duration)], null, null, 30, VideoCodec.H264,
            RecordingQualityPresets.HighQuality);
        var progress = new Progress<ExportProgress>(p =>
        {
            if (p.Fraction > 0.2)
            {
                cts.Cancel();
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exporter.ExportAsync(plan, false, progress, cts.Token));
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(output + ".partial"));
    }

    public void Dispose()
    {
        _graphics.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
