using MComic.Application.Abstractions.Common;
using MComic.Application.Exceptions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Thread-safely initializes the local SQLite database, verifies basic database integrity,
/// validates schema version compatibility, and applies pending versioned migrations inside transactions.
/// </summary>
/// <param name="connectionFactory">The factory used to open SQLite connections.</param>
/// <param name="migrations">The registered schema migrations ordered by target version.</param>
/// <param name="dateTimeProvider">The clock provider used to record migration timestamps.</param>
/// <param name="logger">The logger used for technical initialization diagnostics.</param>
public sealed class SqliteDatabaseInitializer(
    ISqliteConnectionFactory connectionFactory,
    IEnumerable<ISqliteSchemaMigration> migrations,
    IDateTimeProvider dateTimeProvider,
    ILogger<SqliteDatabaseInitializer> logger) : ISqliteDatabaseInitializer
{
    /// <summary>
    /// Serializes concurrent database initialization attempts within the process.
    /// </summary>
    private readonly SemaphoreSlim _initializationLock = new(1, 1);

    /// <summary>
    /// Stores the validated, strictly ascending list of schema migrations.
    /// </summary>
    private readonly IReadOnlyList<ISqliteSchemaMigration> _orderedMigrations = ValidateAndOrderMigrations(migrations);

    /// <summary>
    /// Indicates whether database initialization has already succeeded for this initializer instance.
    /// </summary>
    private volatile bool _isInitialized;

    /// <inheritdoc />
    public int LatestSchemaVersion => _orderedMigrations.Count > 0
        ? _orderedMigrations[^1].TargetVersion
        : 0;

    /// <inheritdoc />
    public async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_isInitialized)
        {
            return;
        }

        await _initializationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_isInitialized)
            {
                return;
            }

            await InitializeCoreAsync(cancellationToken).ConfigureAwait(false);
            _isInitialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> GetSchemaVersionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
            .ConfigureAwait(false);

        return await ReadUserVersionAsync(connection, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes integrity validation, schema version verification, and pending migrations.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous initialization work.</returns>
    private async Task InitializeCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            await VerifyIntegrityAsync(connection, cancellationToken).ConfigureAwait(false);

            var currentVersion = await ReadUserVersionAsync(connection, cancellationToken)
                .ConfigureAwait(false);

            if (currentVersion < 0)
            {
                throw new PersistenceException(
                    $"SQLite database reports an invalid negative schema version ({currentVersion}). User data has not been modified.");
            }

            if (currentVersion > LatestSchemaVersion)
            {
                throw new PersistenceException(
                    $"SQLite database schema version {currentVersion} is newer than the maximum supported version {LatestSchemaVersion}. " +
                    "Refusing to open or downgrade the database to protect user data.");
            }

            var pendingMigrations = _orderedMigrations
                .Where(migration => migration.TargetVersion > currentVersion)
                .ToList();

            if (pendingMigrations.Count == 0)
            {
                return;
            }

            foreach (var migration in pendingMigrations)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await using var transaction = (SqliteTransaction)await connection
                    .BeginTransactionAsync(cancellationToken)
                    .ConfigureAwait(false);

                try
                {
                    await migration.ApplyAsync(connection, transaction, cancellationToken)
                        .ConfigureAwait(false);

                    await RecordMigrationAsync(connection, transaction, migration, cancellationToken)
                        .ConfigureAwait(false);

                    await SetUserVersionAsync(connection, transaction, migration.TargetVersion, cancellationToken)
                        .ConfigureAwait(false);

                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

                    logger.LogInformation(
                        "Applied SQLite schema migration v{TargetVersion}: {Description}",
                        migration.TargetVersion,
                        migration.Description);
                }
                catch
                {
                    await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"SQLite database initialization failed (SQLite error {ex.SqliteErrorCode}). User data was not deleted.",
                ex);
        }
    }

    /// <summary>
    /// Runs <c>PRAGMA quick_check</c> to detect database corruption before applying queries or migrations.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous integrity check.</returns>
    private static async Task VerifyIntegrityAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check(1);";

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        var status = Convert.ToString(result);

        if (!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new PersistenceException(
                $"SQLite database integrity check failed with status '{status ?? "unknown"}'. User data has not been deleted.");
        }
    }

    /// <summary>
    /// Reads the current integer value of <c>PRAGMA user_version</c>.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current schema version integer.</returns>
    private static async Task<int> ReadUserVersionAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";

        var rawValue = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(rawValue);
    }

    /// <summary>
    /// Updates <c>PRAGMA user_version</c> inside the active migration transaction.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active migration transaction.</param>
    /// <param name="version">The new integer schema version.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous update.</returns>
    private static async Task SetUserVersionAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int version,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA user_version = {version};";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Inserts or updates the audit row in <c>schema_migrations</c> for the applied migration.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active migration transaction.</param>
    /// <param name="migration">The applied migration.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    private async Task RecordMigrationAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ISqliteSchemaMigration migration,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                description TEXT NOT NULL,
                applied_at TEXT NOT NULL
            );

            INSERT INTO schema_migrations (version, description, applied_at)
            VALUES ($version, $description, $applied_at)
            ON CONFLICT(version) DO UPDATE SET
                description = excluded.description,
                applied_at = excluded.applied_at;
            """;

        command.Parameters.AddWithValue("$version", migration.TargetVersion);
        command.Parameters.AddWithValue("$description", migration.Description);
        command.Parameters.AddWithValue("$applied_at", dateTimeProvider.UtcNow.ToString("O"));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Validates registered migrations for positive, unique versions and sorts them in ascending order.
    /// </summary>
    /// <param name="migrations">The registered migration sequence.</param>
    /// <returns>The validated, ascending list of migrations.</returns>
    private static IReadOnlyList<ISqliteSchemaMigration> ValidateAndOrderMigrations(
        IEnumerable<ISqliteSchemaMigration> migrations)
    {
        ArgumentNullException.ThrowIfNull(migrations);

        var ordered = migrations
            .OrderBy(migration => migration.TargetVersion)
            .ToList();

        var seenVersions = new HashSet<int>();
        foreach (var migration in ordered)
        {
            if (migration is null)
            {
                throw new InvalidOperationException("Registered SQLite migrations cannot contain null entries.");
            }

            if (migration.TargetVersion <= 0)
            {
                throw new InvalidOperationException(
                    $"SQLite migration '{migration.GetType().Name}' must declare a positive TargetVersion.");
            }

            if (!seenVersions.Add(migration.TargetVersion))
            {
                throw new InvalidOperationException(
                    $"Duplicate SQLite migration TargetVersion detected: {migration.TargetVersion}.");
            }
        }

        return ordered.AsReadOnly();
    }
}
