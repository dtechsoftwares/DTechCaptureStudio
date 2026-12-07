namespace DTechCaptureStudio.Infrastructure.Data;

/// <summary>A forward-only schema change. Versions must be unique and increasing.</summary>
public sealed record Migration(int Version, string Name, string Sql);

/// <summary>All schema migrations shipped with this build, in order.</summary>
public static class Migrations
{
    /// <summary>The migrations. Never edit a released migration; add a new one instead.</summary>
    public static IReadOnlyList<Migration> All { get; } =
    [
        new(1, "Create recordings and quality presets", """
            CREATE TABLE recordings (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                file_path        TEXT    NOT NULL UNIQUE,
                title            TEXT    NOT NULL,
                created_utc      TEXT    NOT NULL,
                duration_ms      INTEGER NOT NULL DEFAULT 0 CHECK (duration_ms >= 0),
                width            INTEGER NOT NULL CHECK (width > 0),
                height           INTEGER NOT NULL CHECK (height > 0),
                frames_per_second REAL   NOT NULL CHECK (frames_per_second > 0),
                container        TEXT    NOT NULL,
                video_codec      TEXT    NOT NULL,
                audio_codec      TEXT    NULL,
                size_bytes       INTEGER NOT NULL DEFAULT 0 CHECK (size_bytes >= 0),
                thumbnail_path   TEXT    NULL,
                status           TEXT    NOT NULL DEFAULT 'Completed'
            );
            CREATE INDEX ix_recordings_created ON recordings (created_utc);

            CREATE TABLE custom_quality_presets (
                id                    TEXT    PRIMARY KEY,
                display_name          TEXT    NOT NULL,
                rate_control          TEXT    NOT NULL,
                base_bitrate_kbps     INTEGER NOT NULL CHECK (base_bitrate_kbps >= 0),
                keyframe_interval_s   INTEGER NOT NULL CHECK (keyframe_interval_s > 0),
                created_utc           TEXT    NOT NULL
            );
            """),
    ];
}
