namespace DTechCaptureStudio.Core.Library;

/// <summary>Outcome of a recording as stored in the library.</summary>
public enum RecordingStatus
{
    /// <summary>Finished normally and playable.</summary>
    Completed,

    /// <summary>Stopped early (for example low disk space or the window closed) but finalized and playable.</summary>
    Interrupted,

    /// <summary>Failed; the file may be unplayable.</summary>
    Failed,
}

/// <summary>A recording known to the library.</summary>
public sealed record RecordingEntry(
    long Id,
    string FilePath,
    string Title,
    DateTimeOffset CreatedUtc,
    TimeSpan Duration,
    int Width,
    int Height,
    double FramesPerSecond,
    string Container,
    string VideoCodec,
    string? AudioCodec,
    long SizeBytes,
    string? ThumbnailPath,
    RecordingStatus Status);

/// <summary>Stores and reads library entries.</summary>
public interface IRecordingRepository
{
    /// <summary>Adds an entry and returns it with its new id. A file path already in the library is updated instead.</summary>
    Task<RecordingEntry> AddOrUpdateAsync(RecordingEntry entry, CancellationToken cancellationToken = default);

    /// <summary>All entries, newest first.</summary>
    Task<IReadOnlyList<RecordingEntry>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The entry with <paramref name="id"/>, or null.</summary>
    Task<RecordingEntry?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Records that the file was renamed or moved. Returns false when another entry already uses <paramref name="newPath"/>.</summary>
    Task<bool> UpdatePathAsync(long id, string newPath, string newTitle, CancellationToken cancellationToken = default);

    /// <summary>Stores the thumbnail image path for an entry.</summary>
    Task UpdateThumbnailAsync(long id, string? thumbnailPath, CancellationToken cancellationToken = default);

    /// <summary>Removes the entry from the library. The video file is not touched.</summary>
    Task RemoveAsync(long id, CancellationToken cancellationToken = default);
}
