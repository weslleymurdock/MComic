using Microsoft.Data.Sqlite;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Represents a single versioned SQLite schema migration step executed inside a database transaction.
/// </summary>
public interface ISqliteSchemaMigration
{
    /// <summary>
    /// Gets the positive target schema version reached after this migration completes.
    /// </summary>
    int TargetVersion { get; }

    /// <summary>
    /// Gets a concise technical description of the schema changes applied by this migration.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Executes the schema migration statements within the supplied database transaction.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active transaction wrapping this migration.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous migration operation.</returns>
    Task ApplyAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken);
}
