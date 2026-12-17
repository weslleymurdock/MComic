namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Configures local SQLite database persistence behavior.
/// </summary>
public sealed class SqlitePersistenceOptions
{
    /// <summary>
    /// The default SQLite database file name stored under the <c>Database/</c> directory.
    /// </summary>
    public const string DefaultDatabaseFileName = "mcomic.db";

    /// <summary>
    /// Gets or sets the database file name stored inside the resolved database directory.
    /// </summary>
    public string DatabaseFileName { get; set; } = DefaultDatabaseFileName;

    /// <summary>
    /// Gets or sets the busy timeout applied to SQLite connections when contending for locks.
    /// </summary>
    public TimeSpan BusyTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets a value indicating whether SQLite Write-Ahead Logging (WAL) mode should be enabled.
    /// </summary>
    public bool EnableWalMode { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether SQLite connection pooling is enabled.
    /// </summary>
    public bool EnableConnectionPooling { get; set; } = true;
}
