using Microsoft.Data.Sqlite;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Creates and opens configured <see cref="SqliteConnection"/> instances for local persistence operations.
/// </summary>
public interface ISqliteConnectionFactory
{
    /// <summary>
    /// Gets the resolved absolute path to the SQLite database file.
    /// </summary>
    string DatabaseFilePath { get; }

    /// <summary>
    /// Creates, opens, and configures a new <see cref="SqliteConnection"/> for asynchronous database work.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An open <see cref="SqliteConnection"/> instance. The caller is responsible for disposing it.</returns>
    Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken);
}
