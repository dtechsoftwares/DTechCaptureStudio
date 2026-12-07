using DTechCaptureStudio.Core.Recording;

namespace DTechCaptureStudio.Tests.Unit;

public class RecordingFileNamerTests
{
    private static readonly FileNameContext Context = new(
        new DateTimeOffset(2026, 12, 7, 9, 5, 3, TimeSpan.Zero), "Screen", Resolution.Uhd2160, 60);

    [Fact]
    public void Default_pattern_produces_sortable_name()
    {
        Assert.Equal("DTech Capture 2026-12-07 09-05-03", RecordingFileNamer.BuildBaseName(RecordingFileNamer.DefaultPattern, Context));
    }

    [Fact]
    public void All_tokens_expand()
    {
        string name = RecordingFileNamer.BuildBaseName("{mode} {width}x{height} {fps}fps {date}", Context);

        Assert.Equal("Screen 3840x2160 60fps 2026-12-07", name);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Recording", false)]
    [InlineData("Recording {mode}", false)]
    [InlineData("Recording {date} {unknown}", false)]
    [InlineData("Recording {date", false)]
    [InlineData("{time}", true)]
    [InlineData("Clip {date} {mode}", true)]
    public void Pattern_validation(string? pattern, bool valid)
    {
        Assert.Equal(valid, RecordingFileNamer.IsValidPattern(pattern));
    }

    [Fact]
    public void Invalid_pattern_throws()
    {
        Assert.Throws<ArgumentException>(() => RecordingFileNamer.BuildBaseName("no tokens", Context));
    }

    [Theory]
    [InlineData("a<b>c:d\"e/f\\g|h?i*j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("  name ending with dots... ", "name ending with dots")]
    [InlineData("two  spaces", "two spaces")]
    [InlineData("CON", "_CON")]
    [InlineData("...", "Recording")]
    public void Sanitize_produces_windows_safe_names(string input, string expected)
    {
        Assert.Equal(expected, RecordingFileNamer.Sanitize(input));
    }

    [Fact]
    public void Sanitize_limits_length()
    {
        Assert.Equal(120, RecordingFileNamer.Sanitize(new string('x', 500)).Length);
    }

    [Fact]
    public void Unique_path_appends_counter_when_taken()
    {
        string folder = Path.Combine(Path.GetTempPath(), "rec");
        var taken = new HashSet<string>
        {
            Path.Combine(folder, "Clip.mp4"),
            Path.Combine(folder, "Clip (2).mp4"),
        };

        string path = RecordingFileNamer.GetUniquePath(folder, "Clip", "mp4", taken.Contains);

        Assert.Equal(Path.Combine(folder, "Clip (3).mp4"), path);
    }

    [Fact]
    public void Unique_path_returns_plain_name_when_free()
    {
        string folder = Path.Combine(Path.GetTempPath(), "rec");

        Assert.Equal(Path.Combine(folder, "Clip.mkv"), RecordingFileNamer.GetUniquePath(folder, "Clip", ".mkv", _ => false));
    }
}
