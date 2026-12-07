using DTechCaptureStudio.Core.Library;

namespace DTechCaptureStudio.Tests.Unit;

public class LibraryQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.FromHours(1));

    private static RecordingEntry E(long id, string title, double ageDays, int height, double minutes, long size) =>
        new(id, $@"C:\Videos\{title}.mp4", title, Now.AddDays(-ageDays).ToUniversalTime(), TimeSpan.FromMinutes(minutes),
            height * 16 / 9, height, 30, "MP4", "H.264", null, size, null, RecordingStatus.Completed);

    private static readonly RecordingEntry[] All =
    [
        E(1, "Team demo", 0.1, 1080, 5, 300),
        E(2, "Bug report", 3, 720, 0.5, 20),
        E(3, "Tutorial part 1", 20, 1440, 25, 900),
        E(4, "Gameplay", 60, 2160, 12, 5000),
    ];

    [Fact]
    public void Default_is_newest_first_with_everything()
    {
        Assert.Equal([1L, 2, 3, 4], new LibraryQuery().Apply(All, Now).Select(e => e.Id));
    }

    [Theory]
    [InlineData("demo", new long[] { 1 })]
    [InlineData("TUTORIAL 1", new long[] { 3 })]
    [InlineData("  ", new long[] { 1, 2, 3, 4 })]
    [InlineData("nothing", new long[] { })]
    public void Search_matches_every_word_in_any_case(string search, long[] expected)
    {
        Assert.Equal(expected, new LibraryQuery(Search: search).Apply(All, Now).Select(e => e.Id));
    }

    [Theory]
    [InlineData(LibraryDateFilter.Today, new long[] { 1 })]
    [InlineData(LibraryDateFilter.Last7Days, new long[] { 1, 2 })]
    [InlineData(LibraryDateFilter.Last30Days, new long[] { 1, 2, 3 })]
    public void Date_filters(LibraryDateFilter filter, long[] expected)
    {
        Assert.Equal(expected, new LibraryQuery(Date: filter).Apply(All, Now).Select(e => e.Id));
    }

    [Theory]
    [InlineData(LibraryResolutionFilter.UpTo720p, new long[] { 2 })]
    [InlineData(LibraryResolutionFilter.FullHd1080p, new long[] { 1 })]
    [InlineData(LibraryResolutionFilter.Qhd1440p, new long[] { 3 })]
    [InlineData(LibraryResolutionFilter.Uhd4KAndAbove, new long[] { 4 })]
    public void Resolution_filters(LibraryResolutionFilter filter, long[] expected)
    {
        Assert.Equal(expected, new LibraryQuery(Resolution: filter).Apply(All, Now).Select(e => e.Id));
    }

    [Theory]
    [InlineData(LibraryDurationFilter.UnderOneMinute, new long[] { 2 })]
    [InlineData(LibraryDurationFilter.OneToTenMinutes, new long[] { 1 })]
    [InlineData(LibraryDurationFilter.OverTenMinutes, new long[] { 3, 4 })]
    public void Duration_filters(LibraryDurationFilter filter, long[] expected)
    {
        Assert.Equal(expected, new LibraryQuery(Duration: filter).Apply(All, Now).Select(e => e.Id));
    }

    [Theory]
    [InlineData(LibrarySort.Oldest, new long[] { 4, 3, 2, 1 })]
    [InlineData(LibrarySort.Longest, new long[] { 3, 4, 1, 2 })]
    [InlineData(LibrarySort.Shortest, new long[] { 2, 1, 4, 3 })]
    [InlineData(LibrarySort.Largest, new long[] { 4, 3, 1, 2 })]
    [InlineData(LibrarySort.Smallest, new long[] { 2, 1, 3, 4 })]
    [InlineData(LibrarySort.Name, new long[] { 2, 4, 1, 3 })]
    public void Sorts(LibrarySort sort, long[] expected)
    {
        Assert.Equal(expected, new LibraryQuery(Sort: sort).Apply(All, Now).Select(e => e.Id));
    }

    [Fact]
    public void Filters_combine()
    {
        var result = new LibraryQuery(Search: "t", Date: LibraryDateFilter.Last30Days, Duration: LibraryDurationFilter.OverTenMinutes).Apply(All, Now);
        Assert.Equal([3L], result.Select(e => e.Id));
    }
}

public class LibraryFileNamesTests
{
    [Theory]
    [InlineData("My demo")]
    [InlineData("Release 1.2 walkthrough")]
    [InlineData("Ünïcødé 名前")]
    public void Accepts_normal_names(string name) => Assert.Null(LibraryFileNames.Validate(name));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    [InlineData("what?")]
    [InlineData("star*")]
    [InlineData("trailing.")]
    [InlineData("trailing ")]
    [InlineData(" leading")]
    [InlineData("CON")]
    [InlineData("com1.backup")]
    [InlineData("tab\there")]
    public void Rejects_names_windows_cannot_use(string name) => Assert.NotNull(LibraryFileNames.Validate(name));

    [Fact]
    public void Rejects_overlong_names() => Assert.NotNull(LibraryFileNames.Validate(new string('a', LibraryFileNames.MaxLength + 1)));

    [Fact]
    public void Renamed_path_keeps_folder_and_extension()
    {
        string original = Path.Combine("videos", "DTech Screen 2026-12-07.mp4");
        Assert.Equal(Path.Combine("videos", "Demo.mp4"), LibraryFileNames.RenamedPath(original, " Demo "));
    }
}
