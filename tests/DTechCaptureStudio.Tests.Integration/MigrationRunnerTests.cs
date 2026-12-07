using Dapper;
using DTechCaptureStudio.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace DTechCaptureStudio.Tests.Integration;

public class MigrationRunnerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (SqliteConnectionFactory Factory, string Path) CreateDatabase(TempFolder temp)
    {
        string path = Path.Combine(temp.Path, "test.db");
        return (new SqliteConnectionFactory($"Data Source={path};Pooling=False"), path);
    }

    [Fact]
    public async Task Fresh_database_reaches_latest_version_with_tables()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        var runner = new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance);

        int version = await runner.MigrateAsync(Ct);

        Assert.Equal(runner.LatestVersion, version);
        await using var connection = await factory.OpenAsync(Ct);
        var tables = (await connection.QueryAsync<string>("SELECT name FROM sqlite_master WHERE type = 'table'")).ToHashSet();
        Assert.Contains("recordings", tables);
        Assert.Contains("custom_quality_presets", tables);
        Assert.Contains("schema_migrations", tables);
    }

    [Fact]
    public async Task Running_twice_applies_each_migration_once()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        var runner = new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance);

        await runner.MigrateAsync(Ct);
        await runner.MigrateAsync(Ct);

        await using var connection = await factory.OpenAsync(Ct);
        long rows = await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM schema_migrations");
        Assert.Equal(Migrations.All.Count, rows);
    }

    [Fact]
    public async Task New_migrations_apply_on_top_of_existing_ones()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        await new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);

        var extended = Migrations.All.Append(new Migration(99, "Add notes", "ALTER TABLE recordings ADD COLUMN notes TEXT NULL;")).ToArray();
        int version = await new MigrationRunner(factory, extended, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);

        Assert.Equal(99, version);
        await using var connection = await factory.OpenAsync(Ct);
        var columns = await connection.QueryAsync<string>("SELECT name FROM pragma_table_info('recordings')");
        Assert.Contains("notes", columns);
    }

    [Fact]
    public async Task Failed_migration_rolls_back_and_keeps_previous_version()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        var migrations = new[]
        {
            new Migration(1, "Good", "CREATE TABLE a (id INTEGER PRIMARY KEY);"),
            new Migration(2, "Bad", "CREATE TABLE b (id INTEGER PRIMARY KEY); THIS IS NOT SQL;"),
        };

        await Assert.ThrowsAsync<SqliteException>(() => new MigrationRunner(factory, migrations, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct));

        await using var connection = await factory.OpenAsync(Ct);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT MAX(version) FROM schema_migrations"));
        var tables = await connection.QueryAsync<string>("SELECT name FROM sqlite_master WHERE type = 'table'");
        Assert.DoesNotContain("b", tables);
    }

    [Fact]
    public async Task Database_newer_than_app_is_refused()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        var future = Migrations.All.Append(new Migration(500, "Future", "SELECT 1;")).ToArray();
        await new MigrationRunner(factory, future, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);

        var current = new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => current.MigrateAsync(Ct));
        Assert.Contains("newer", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_versions_are_rejected()
    {
        var duplicate = new[] { new Migration(1, "A", "SELECT 1;"), new Migration(1, "B", "SELECT 1;") };

        Assert.Throws<ArgumentException>(() => new MigrationRunner(new SqliteConnectionFactory("Data Source=:memory:"), duplicate, NullLogger<MigrationRunner>.Instance));
    }

    [Fact]
    public async Task Recordings_table_enforces_constraints()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        await new MigrationRunner(factory, NullLogger<MigrationRunner>.Instance).MigrateAsync(Ct);
        await using var connection = await factory.OpenAsync(Ct);

        await Assert.ThrowsAsync<SqliteException>(() => connection.ExecuteAsync(
            """
            INSERT INTO recordings (file_path, title, created_utc, width, height, frames_per_second, container, video_codec)
            VALUES ('a.mp4', 'A', '2026-12-07', 0, 1080, 60, 'mp4', 'h264')
            """));
    }

    [Fact]
    public async Task Connections_use_wal_and_foreign_keys()
    {
        using var temp = new TempFolder();
        var (factory, _) = CreateDatabase(temp);
        await using var connection = await factory.OpenAsync(Ct);

        Assert.Equal("wal", await connection.ExecuteScalarAsync<string>("PRAGMA journal_mode"));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("PRAGMA foreign_keys"));
    }
}
