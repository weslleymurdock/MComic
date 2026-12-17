using MComic.Application.Exceptions;
using MComic.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Creates per-operation <see cref="SqliteConnection"/> instances configured with foreign-key enforcement,
/// busy timeouts, and optional WAL journaling.
/// </summary>
/// <param name="directoryResolver">The storage directory resolver supplying the database location.</param>
/// <param name="options">The SQLite persistence configuration options.</param>
public sealed class SqliteConnectionFactory(
    IStorageDirectoryResolver directoryResolver,
    IOptions<SqlitePersistenceOptions> options) : ISqliteConnectionFactory
{
    /// <inheritdoc />
    public string DatabaseFilePath => directoryResolver.DatabaseFilePath;

    /// <inheritdoc />
    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var persistenceOptions = options.Value;
        var busyTimeoutMs = Math.Max(0, (int)persistenceOptions.BusyTimeout.TotalMilliseconds);

        directoryResolver.EnsureDirectoryExists(directoryResolver.DatabaseDirectory);

        var connectionStringBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = directoryResolver.DatabaseFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            Pooling = persistenceOptions.EnableConnectionPooling,
            DefaultTimeout = Math.Max(1, (int)Math.Ceiling(persistenceOptions.BusyTimeout.TotalSeconds)),
        };

        var connection = new SqliteConnection(connectionStringBuilder.ToString());
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var pragmaCommand = connection.CreateCommand();
            pragmaCommand.CommandText = persistenceOptions.EnableWalMode
                ? $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = {busyTimeoutMs}; PRAGMA journal_mode = WAL;"
                : $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = {busyTimeoutMs};";

            await pragmaCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch (SqliteException ex)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw new PersistenceException(
                $"Failed to open SQLite database at '{directoryResolver.DatabaseFilePath}' (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
