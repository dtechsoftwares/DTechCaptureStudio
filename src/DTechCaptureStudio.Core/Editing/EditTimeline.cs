namespace DTechCaptureStudio.Core.Editing;

/// <summary>A span of the source video, start inclusive, end exclusive.</summary>
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public TimeSpan Duration => End - Start;

    public bool Contains(TimeSpan t) => t >= Start && t < End;
}

/// <summary>
/// The parts of a source video that are kept, in order. Starts as the whole video; trimming and cutting remove
/// time. Segments are always sorted, non-overlapping, inside the source and at least <see cref="MinimumSegment"/> long.
/// </summary>
public sealed class EditTimeline
{
    /// <summary>Shorter pieces are dropped: they would be a frame or two at most.</summary>
    public static readonly TimeSpan MinimumSegment = TimeSpan.FromMilliseconds(100);

    private readonly List<TimeRange> _segments = [];

    public EditTimeline(TimeSpan sourceDuration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sourceDuration, TimeSpan.Zero);
        SourceDuration = sourceDuration;
        Reset();
    }

    public TimeSpan SourceDuration { get; }

    /// <summary>Kept parts of the source, in playback order.</summary>
    public IReadOnlyList<TimeRange> Segments => _segments;

    /// <summary>Length of the exported video.</summary>
    public TimeSpan OutputDuration => TimeSpan.FromTicks(_segments.Sum(s => s.Duration.Ticks));

    /// <summary>True when nothing has been removed.</summary>
    public bool IsUnchanged => _segments.Count == 1 && _segments[0].Start == TimeSpan.Zero && _segments[0].End == SourceDuration;

    /// <summary>Keeps everything again.</summary>
    public void Reset()
    {
        _segments.Clear();
        _segments.Add(new TimeRange(TimeSpan.Zero, SourceDuration));
    }

    /// <summary>Removes everything before <paramref name="start"/> (source time). Returns false if nothing would remain.</summary>
    public bool TrimStart(TimeSpan start) => Remove(new TimeRange(TimeSpan.Zero, Clamp(start)));

    /// <summary>Removes everything after <paramref name="end"/> (source time). Returns false if nothing would remain.</summary>
    public bool TrimEnd(TimeSpan end) => Remove(new TimeRange(Clamp(end), SourceDuration));

    /// <summary>Removes <paramref name="range"/> (source time) from wherever it is kept. Returns false if nothing would remain.</summary>
    public bool Cut(TimeRange range) => Remove(new TimeRange(Clamp(range.Start), Clamp(range.End)));

    /// <summary>Converts a source time to the matching time in the export, or null when that moment was removed.</summary>
    public TimeSpan? ToOutputTime(TimeSpan sourceTime)
    {
        var offset = TimeSpan.Zero;
        foreach (var s in _segments)
        {
            if (s.Contains(sourceTime))
            {
                return offset + (sourceTime - s.Start);
            }

            offset += s.Duration;
        }

        return null;
    }

    /// <summary>Converts an export time back to the source.</summary>
    public TimeSpan ToSourceTime(TimeSpan outputTime)
    {
        var remaining = outputTime < TimeSpan.Zero ? TimeSpan.Zero : outputTime;
        foreach (var s in _segments)
        {
            if (remaining < s.Duration)
            {
                return s.Start + remaining;
            }

            remaining -= s.Duration;
        }

        return _segments[^1].End;
    }

    private TimeSpan Clamp(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t > SourceDuration ? SourceDuration : t;

    private bool Remove(TimeRange cut)
    {
        if (cut.End <= cut.Start)
        {
            return true;
        }

        var result = new List<TimeRange>();
        foreach (var s in _segments)
        {
            if (cut.End <= s.Start || cut.Start >= s.End)
            {
                result.Add(s);
                continue;
            }

            if (cut.Start > s.Start)
            {
                result.Add(new TimeRange(s.Start, cut.Start));
            }

            if (cut.End < s.End)
            {
                result.Add(new TimeRange(cut.End, s.End));
            }
        }

        result.RemoveAll(s => s.Duration < MinimumSegment);
        if (result.Count == 0)
        {
            return false;
        }

        _segments.Clear();
        _segments.AddRange(result);
        return true;
    }
}

/// <summary>Everything an export needs: which parts, crop, size, audio and encoding.</summary>
/// <param name="SourcePath">Video to read.</param>
/// <param name="OutputPath">MP4 to write; must differ from the source.</param>
/// <param name="Segments">Parts of the source to keep, in order.</param>
/// <param name="Crop">Area of the source frame to keep, in source pixels, or null for the whole frame.</param>
/// <param name="OutputSize">Encoded size, or null for the cropped size. The picture is letterboxed to fit.</param>
/// <param name="FramesPerSecond">Output frame rate.</param>
/// <param name="Codec">Output codec.</param>
/// <param name="Quality">Quality preset.</param>
/// <param name="Volume">Audio gain, 0 to 2.</param>
/// <param name="RemoveAudio">True to export without sound.</param>
public sealed record ExportPlan(
    string SourcePath,
    string OutputPath,
    IReadOnlyList<TimeRange> Segments,
    Capture.ScreenRect? Crop,
    Recording.Resolution? OutputSize,
    int FramesPerSecond,
    Recording.VideoCodec Codec,
    Recording.RecordingQualityPreset Quality,
    double Volume = 1.0,
    bool RemoveAudio = false)
{
    /// <summary>True when the export only cuts time, so the file can be copied without re-encoding.</summary>
    public bool IsTimeOnly(int sourceWidth, int sourceHeight, Recording.VideoCodec sourceCodec) =>
        Crop is null && (OutputSize is null || (OutputSize.Value.Width == sourceWidth && OutputSize.Value.Height == sourceHeight))
        && Math.Abs(Volume - 1.0) < 0.001 && !RemoveAudio && Codec == sourceCodec;

    /// <summary>Returns problems that make the plan impossible, or an empty list.</summary>
    public IReadOnlyList<string> Validate(int sourceWidth, int sourceHeight)
    {
        var problems = new List<string>();
        if (string.Equals(Path.GetFullPath(SourcePath), Path.GetFullPath(OutputPath), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("Export to a new file; the original cannot be overwritten while it is being read.");
        }

        if (Segments.Count == 0 || Segments.Any(s => s.Duration <= TimeSpan.Zero))
        {
            problems.Add("Nothing is left to export.");
        }

        if (Crop is { } c && (c.X < 0 || c.Y < 0 || c.Width < 16 || c.Height < 16 || c.X + c.Width > sourceWidth || c.Y + c.Height > sourceHeight))
        {
            problems.Add("The crop area must be inside the video and at least 16 × 16 pixels.");
        }

        if (OutputSize is { } o && (o.Width < 16 || o.Height < 16 || o.Width > 7680 || o.Height > 4320))
        {
            problems.Add("The output size must be between 16 × 16 and 7680 × 4320.");
        }

        if (FramesPerSecond is < 1 or > 240)
        {
            problems.Add("The frame rate must be between 1 and 240.");
        }

        if (Volume is < 0 or > 2 || double.IsNaN(Volume))
        {
            problems.Add("Volume must be between 0% and 200%.");
        }

        return problems;
    }
}
