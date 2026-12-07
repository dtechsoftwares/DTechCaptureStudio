using Dapper;
using Microsoft.Extensions.Logging;

namespace DTechCaptureStudio.Infrastructure.Data;

/// <summary>Brings the database schema up to date at start-up.</summary>
public interface IDatabaseMigrator
{
    /// <summary>Applies all pending migrations and returns the resulting schema version.</summary>
    Task<int> MigrateAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Applies <see cref="Migration"/>s in version order, each in its own transaction, and records them in a
/// <c>schema_migrations</c> table. A database newer than this build is refused rather than modified,
/// which protects user data after a rollback to an older version.
/// </summary>
public sealed partial class MigrationRunner : IDatabaseMigrator
{
    private readonly IDbConnectionFactory _connections;
    private readonly Migration[] _migrations;
    private readonly ILogger<MigrationRunner> _logger;

    public MigrationRunner(IDbConnectionFactory connections, ILogger<MigrationRunner> logger)
        : this(connections, Migrations.All, logger)
    {
    }

    /// <summary>Creates a runner for an explicit migration list (used by tests).</summary>
    public MigrationRunner(IDbConnectionFactory connections, IReadOnlyList<Migration> migrations, ILogger<MigrationRunner> logger)
    {
        _connections = connections;
        _logger = logger;
        _migrations = Validate(migrations);
    }

    /// <summary>The highest version this build knows.</summary>
    public int LatestVersion => _migrations.Length == 0 ? 0 : _migrations[^1].Version;

    /// <inheritdoc />
    public async Task<int> MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connections.OpenAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version     INTEGER PRIMARY KEY,
                name        TEXT NOT NULL,
                applied_utc TEXT NOT NULL
            );
            """,
            cancellationToken: cancellationToken));

        int current = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COALESCE(MAX(version), 0) FROM schema_migrations;", cancellationToken: cancellationToken));

        if (current > LatestVersion)
        {
            throw new InvalidOperationException(
                $"The database schema (version {current}) is newer than this version of the app supports ({LatestVersion}). " +
                "Update the app, or restore the database backup made before the last update.");
        }

        foreach (var migration in _migrations.Where(m => m.Version > current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(migration.Sql, transaction: transaction, cancellationToken: cancellationToken));
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO schema_migrations (version, name, applied_utc) VALUES (@Version, @Name, @AppliedUtc);",
                new { migration.Version, migration.Name, AppliedUtc = DateTime.UtcNow.ToString("O") },
                transaction,
                cancellationToken: cancellationToken));
            await transaction.CommitAsync(cancellationToken);

            LogMigrationApplied(migration.Version, migration.Name);
            current = migration.Version;
        }

        return current;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied database migration {Version}: {Name}")]
    private partial void LogMigrationApplied(int version, string name);

    private static Migration[] Validate(IReadOnlyList<Migration> migrations)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        var ordered = migrations.OrderBy(m => m.Version).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            if (ordered[i].Version <= 0)
            {
                throw new ArgumentException($"Migration '{ordered[i].Name}' has a non-positive version.", nameof(migrations));
            }

            if (i > 0 && ordered[i].Version == ordered[i - 1].Version)
            {
                throw new ArgumentException($"Duplicate migration version {ordered[i].Version}.", nameof(migrations));
            }
        }

        return ordered;
    }
}
