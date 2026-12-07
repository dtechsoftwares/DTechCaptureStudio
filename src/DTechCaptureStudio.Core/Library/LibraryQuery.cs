namespace DTechCaptureStudio.Core.Library;

/// <summary>Date filter for the library.</summary>
public enum LibraryDateFilter
{
    Any,
    Today,
    Last7Days,
    Last30Days,
}

/// <summary>Resolution filter, by output height.</summary>
public enum LibraryResolutionFilter
{
    Any,
    UpTo720p,
    FullHd1080p,
    Qhd1440p,
    Uhd4KAndAbove,
}

/// <summary>Duration filter.</summary>
public enum LibraryDurationFilter
{
    Any,
    UnderOneMinute,
    OneToTenMinutes,
    OverTenMinutes,
}

/// <summary>Sort order.</summary>
public enum LibrarySort
{
    Newest,
    Oldest,
    Longest,
    Shortest,
    Largest,
    Smallest,
    Name,
}

/// <summary>Search, filters and sort for the recordings library. Search matches title or file name, any case.</summary>
public sealed record LibraryQuery(
    string? Search = null,
    LibraryDateFilter Date = LibraryDateFilter.Any,
    LibraryResolutionFilter Resolution = LibraryResolutionFilter.Any,
    LibraryDurationFilter Duration = LibraryDurationFilter.Any,
    LibrarySort Sort = LibrarySort.Newest)
{
    /// <summary>Applies the query to <paramref name="entries"/>. <paramref name="now"/> is local time, for "today".</summary>
    public IReadOnlyList<RecordingEntry> Apply(IEnumerable<RecordingEntry> entries, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entries);
        string[] words = (Search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var filtered = entries.Where(e => MatchesSearch(e, words) && MatchesDate(e, now) && MatchesResolution(e) && MatchesDuration(e));
        return (Sort switch
        {
            LibrarySort.Oldest => filtered.OrderBy(e => e.CreatedUtc).ThenBy(e => e.Id),
            LibrarySort.Longest => filtered.OrderByDescending(e => e.Duration).ThenByDescending(e => e.CreatedUtc),
            LibrarySort.Shortest => filtered.OrderBy(e => e.Duration).ThenByDescending(e => e.CreatedUtc),
            LibrarySort.Largest => filtered.OrderByDescending(e => e.SizeBytes).ThenByDescending(e => e.CreatedUtc),
            LibrarySort.Smallest => filtered.OrderBy(e => e.SizeBytes).ThenByDescending(e => e.CreatedUtc),
            LibrarySort.Name => filtered.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(e => e.CreatedUtc),
            _ => filtered.OrderByDescending(e => e.CreatedUtc).ThenByDescending(e => e.Id),
        }).ToList();
    }

    private static bool MatchesSearch(RecordingEntry e, string[] words) =>
        words.All(w => e.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                       || Path.GetFileName(e.FilePath).Contains(w, StringComparison.CurrentCultureIgnoreCase));

    private bool MatchesDate(RecordingEntry e, DateTimeOffset now)
    {
        var local = e.CreatedUtc.ToOffset(now.Offset);
        return Date switch
        {
            LibraryDateFilter.Today => local.Date == now.Date,
            LibraryDateFilter.Last7Days => local >= now.AddDays(-7),
            LibraryDateFilter.Last30Days => local >= now.AddDays(-30),
            _ => true,
        };
    }

    private bool MatchesResolution(RecordingEntry e) => Resolution switch
    {
        LibraryResolutionFilter.UpTo720p => e.Height <= 720,
        LibraryResolutionFilter.FullHd1080p => e.Height is > 720 and <= 1080,
        LibraryResolutionFilter.Qhd1440p => e.Height is > 1080 and <= 1440,
        LibraryResolutionFilter.Uhd4KAndAbove => e.Height > 1440,
        _ => true,
    };

    private bool MatchesDuration(RecordingEntry e) => Duration switch
    {
        LibraryDurationFilter.UnderOneMinute => e.Duration < TimeSpan.FromMinutes(1),
        LibraryDurationFilter.OneToTenMinutes => e.Duration >= TimeSpan.FromMinutes(1) && e.Duration <= TimeSpan.FromMinutes(10),
        LibraryDurationFilter.OverTenMinutes => e.Duration > TimeSpan.FromMinutes(10),
        _ => true,
    };
}
