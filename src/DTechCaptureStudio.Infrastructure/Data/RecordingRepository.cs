using System.Globalization;
using Dapper;
using DTechCaptureStudio.Core.Library;

namespace DTechCaptureStudio.Infrastructure.Data;

/// <summary>SQLite-backed recordings library.</summary>
public sealed class RecordingRepository(IDbConnectionFactory connections) : IRecordingRepository
{
    private const string Columns = """
        id AS Id, file_path AS FilePath, title AS Title, created_utc AS CreatedUtc, duration_ms AS DurationMs,
        width AS Width, height AS Height, frames_per_second AS FramesPerSecond, container AS Container,
        video_codec AS VideoCodec, audio_codec AS AudioCodec, size_bytes AS SizeBytes,
        thumbnail_path AS ThumbnailPath, status AS Status
        """;

    /// <inheritdoc />
    public async Task<RecordingEntry> AddOrUpdateAsync(RecordingEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        long id = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            INSERT INTO recordings (file_path, title, created_utc, duration_ms, width, height, frames_per_second,
                                    container, video_codec, audio_codec, size_bytes, thumbnail_path, status)
            VALUES (@FilePath, @Title, @CreatedUtc, @DurationMs, @Width, @Height, @FramesPerSecond,
                    @Container, @VideoCodec, @AudioCodec, @SizeBytes, @ThumbnailPath, @Status)
            ON CONFLICT (file_path) DO UPDATE SET
                title = excluded.title, duration_ms = excluded.duration_ms, width = excluded.width,
                height = excluded.height, frames_per_second = excluded.frames_per_second,
                container = excluded.container, video_codec = excluded.video_codec,
                audio_codec = excluded.audio_codec, size_bytes = excluded.size_bytes,
                thumbnail_path = excluded.thumbnail_path, status = excluded.status
            RETURNING id;
            """,
            ToRow(entry),
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return entry with { Id = id };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecordingEntry>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM recordings ORDER BY created_utc DESC, id DESC;",
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.Select(FromRow).ToList();
    }

    /// <inheritdoc />
    public async Task<RecordingEntry?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM recordings WHERE id = @id;", new { id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : FromRow(row);
    }

    /// <inheritdoc />
    public async Task<bool> UpdatePathAsync(long id, string newPath, string newTitle, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(newTitle);
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            int changed = await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE recordings SET file_path = @newPath, title = @newTitle WHERE id = @id;",
                new { id, newPath, newTitle }, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return changed == 1;
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            // SQLITE_CONSTRAINT: the new path belongs to another entry.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task UpdateThumbnailAsync(long id, string? thumbnailPath, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE recordings SET thumbnail_path = @thumbnailPath WHERE id = @id;",
            new { id, thumbnailPath }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM recordings WHERE id = @id;", new { id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static object ToRow(RecordingEntry e) => new
    {
        e.FilePath,
        e.Title,
        CreatedUtc = e.CreatedUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
        DurationMs = (long)Math.Max(0, e.Duration.TotalMilliseconds),
        e.Width,
        e.Height,
        e.FramesPerSecond,
        e.Container,
        e.VideoCodec,
        e.AudioCodec,
        SizeBytes = Math.Max(0, e.SizeBytes),
        e.ThumbnailPath,
        Status = e.Status.ToString(),
    };

    private static RecordingEntry FromRow(Row r) => new(
        r.Id, r.FilePath, r.Title,
        DateTimeOffset.Parse(r.CreatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
        TimeSpan.FromMilliseconds(r.DurationMs), (int)r.Width, (int)r.Height, r.FramesPerSecond, r.Container, r.VideoCodec,
        r.AudioCodec, r.SizeBytes, r.ThumbnailPath,
        Enum.TryParse<RecordingStatus>(r.Status, out var status) ? status : RecordingStatus.Completed);

    private sealed class Row
    {
        public long Id { get; init; }

        public string FilePath { get; init; } = string.Empty;

        public string Title { get; init; } = string.Empty;

        public string CreatedUtc { get; init; } = string.Empty;

        public long DurationMs { get; init; }

        public long Width { get; init; }

        public long Height { get; init; }

        public double FramesPerSecond { get; init; }

        public string Container { get; init; } = string.Empty;

        public string VideoCodec { get; init; } = string.Empty;

        public string? AudioCodec { get; init; }

        public long SizeBytes { get; init; }

        public string? ThumbnailPath { get; init; }

        public string Status { get; init; } = string.Empty;
    }
}
