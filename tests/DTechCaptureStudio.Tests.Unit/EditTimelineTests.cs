using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Editing;
using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class EditTimelineTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Starts_with_the_whole_video()
    {
        var t = new EditTimeline(S(60));
        Assert.True(t.IsUnchanged);
        Assert.Equal([new TimeRange(S(0), S(60))], t.Segments);
        Assert.Equal(S(60), t.OutputDuration);
    }

    [Fact]
    public void Trim_start_and_end()
    {
        var t = new EditTimeline(S(60));
        Assert.True(t.TrimStart(S(5)));
        Assert.True(t.TrimEnd(S(50)));
        Assert.Equal([new TimeRange(S(5), S(50))], t.Segments);
        Assert.Equal(S(45), t.OutputDuration);
        Assert.False(t.IsUnchanged);
    }

    [Fact]
    public void Cut_in_the_middle_makes_two_parts_and_maps_times()
    {
        var t = new EditTimeline(S(60));
        Assert.True(t.Cut(new TimeRange(S(10), S(20))));
        Assert.Equal([new TimeRange(S(0), S(10)), new TimeRange(S(20), S(60))], t.Segments);
        Assert.Equal(S(50), t.OutputDuration);
        Assert.Equal(S(5), t.ToOutputTime(S(5)));
        Assert.Null(t.ToOutputTime(S(15)));
        Assert.Equal(S(15), t.ToOutputTime(S(25)));
        Assert.Equal(S(25), t.ToSourceTime(S(15)));
        Assert.Equal(S(60), t.ToSourceTime(S(999)));
    }

    [Fact]
    public void Cuts_across_parts_and_out_of_range_values_are_clamped()
    {
        var t = new EditTimeline(S(60));
        t.Cut(new TimeRange(S(10), S(20)));
        t.Cut(new TimeRange(S(30), S(40)));
        Assert.True(t.Cut(new TimeRange(S(5), S(35))));
        Assert.Equal([new TimeRange(S(0), S(5)), new TimeRange(S(40), S(60))], t.Segments);
        Assert.True(t.TrimEnd(S(500)));
        Assert.True(t.TrimStart(S(-3)));
        Assert.Equal(S(25), t.OutputDuration);
    }

    [Fact]
    public void Removing_everything_is_refused_and_leaves_the_timeline_alone()
    {
        var t = new EditTimeline(S(60));
        Assert.False(t.Cut(new TimeRange(S(0), S(60))));
        Assert.False(t.TrimStart(S(60)));
        Assert.True(t.IsUnchanged);
    }

    [Fact]
    public void Slivers_shorter_than_the_minimum_are_dropped()
    {
        var t = new EditTimeline(S(60));
        Assert.True(t.Cut(new TimeRange(S(0.05), S(30))));
        Assert.Equal([new TimeRange(S(30), S(60))], t.Segments);
    }

    [Fact]
    public void Reset_restores_everything()
    {
        var t = new EditTimeline(S(60));
        t.Cut(new TimeRange(S(10), S(20)));
        t.Reset();
        Assert.True(t.IsUnchanged);
    }
}

public class ExportPlanTests
{
    private static ExportPlan Plan(ScreenRect? crop = null, Resolution? size = null, double volume = 1, bool mute = false, VideoCodec codec = VideoCodec.H264) =>
        new(@"C:\v\in.mp4", @"C:\v\out.mp4", [new TimeRange(TimeSpan.Zero, TimeSpan.FromSeconds(5))], crop, size, 30, codec,
            RecordingQualityPresets.HighQuality, volume, mute);

    [Fact]
    public void Valid_plan_has_no_problems() => Assert.Empty(Plan().Validate(1920, 1080));

    [Fact]
    public void Same_input_and_output_is_refused() =>
        Assert.NotEmpty((Plan() with { OutputPath = @"C:\V\IN.mp4" }).Validate(1920, 1080));

    [Fact]
    public void Crop_outside_the_frame_is_refused() =>
        Assert.NotEmpty(Plan(new ScreenRect(1900, 0, 100, 100)).Validate(1920, 1080));

    [Fact]
    public void Empty_segments_and_bad_volume_are_refused()
    {
        Assert.NotEmpty((Plan() with { Segments = [] }).Validate(1920, 1080));
        Assert.NotEmpty(Plan(volume: 3).Validate(1920, 1080));
    }

    [Fact]
    public void Time_only_detection()
    {
        Assert.True(Plan().IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.True(Plan(size: new Resolution(1920, 1080)).IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.False(Plan(size: new Resolution(1280, 720)).IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.False(Plan(crop: new ScreenRect(0, 0, 100, 100)).IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.False(Plan(volume: 0.5).IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.False(Plan(mute: true).IsTimeOnly(1920, 1080, VideoCodec.H264));
        Assert.False(Plan(codec: VideoCodec.Hevc).IsTimeOnly(1920, 1080, VideoCodec.H264));
    }

    [Theory]
    [InlineData(3840, 2160, 1920, 1080, 1920, 1080)]
    [InlineData(1440, 1080, 1920, 1080, 1440, 1080)]
    [InlineData(1280, 720, 1920, 1080, 1280, 720)]
    [InlineData(2560, 1600, 1920, 1080, 1728, 1080)]
    [InlineData(1001, 501, null, null, 1000, 500)]
    public void Preset_size_keeps_aspect_and_never_upscales(int w, int h, int? maxW, int? maxH, int ew, int eh)
    {
        Resolution? limit = maxW is null ? null : new Resolution(maxW.Value, maxH!.Value);
        Assert.Equal(new Resolution(ew, eh), ExportPreset.FitSize(new Resolution(w, h), limit));
    }
}
