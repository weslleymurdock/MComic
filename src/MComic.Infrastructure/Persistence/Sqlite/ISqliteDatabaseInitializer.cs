namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Ensures the local SQLite database is initialized, verified for integrity, and migrated
/// to the current schema version safely across concurrent callers.
/// </summary>
public interface ISqliteDatabaseInitializer
{
    /// <summary>
    /// Gets the latest supported schema version defined by registered migrations.
    /// </summary>
    int LatestSchemaVersion { get; }

    /// <summary>
    /// Ensures the SQLite database has been verified and migrated to <see cref="LatestSchemaVersion"/>.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous initialization operation.</returns>
    Task EnsureInitializedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads the current <c>PRAGMA user_version</c> stored in the SQLite database.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current database schema version.</returns>
    Task<int> GetSchemaVersionAsync(CancellationToken cancellationToken);
}
