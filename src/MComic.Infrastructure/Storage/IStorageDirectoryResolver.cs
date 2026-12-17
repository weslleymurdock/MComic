namespace MComic.Infrastructure.Storage;

/// <summary>
/// Resolves MComic's logical storage directory layout from platform-provided application directories.
/// </summary>
public interface IStorageDirectoryResolver
{
    /// <summary>
    /// Gets the root private application data directory.
    /// </summary>
    string AppDataDirectory { get; }

    /// <summary>
    /// Gets the root disposable cache directory.
    /// </summary>
    string CacheDirectory { get; }

    /// <summary>
    /// Gets the directory containing the SQLite database files (<c>Database/</c>).
    /// </summary>
    string DatabaseDirectory { get; }

    /// <summary>
    /// Gets the full path to the primary SQLite database file (<c>Database/mcomic.db</c>).
    /// </summary>
    string DatabaseFilePath { get; }

    /// <summary>
    /// Gets the root permanent offline library directory (<c>Library/</c>).
    /// </summary>
    string LibraryDirectory { get; }

    /// <summary>
    /// Gets the directory storing permanent downloaded comic files (<c>Library/Comics/</c>).
    /// </summary>
    string ComicsDirectory { get; }

    /// <summary>
    /// Gets the directory storing permanent downloaded cover images (<c>Library/Covers/</c>).
    /// </summary>
    string CoversDirectory { get; }

    /// <summary>
    /// Gets the disposable cache directory for comic page images (<c>Cache/Pages/</c>).
    /// </summary>
    string CachePagesDirectory { get; }

    /// <summary>
    /// Gets the disposable cache directory for thumbnails (<c>Cache/Thumbnails/</c>).
    /// </summary>
    string CacheThumbnailsDirectory { get; }

    /// <summary>
    /// Gets the temporary staging directory used for atomic writes and downloads (<c>Temporary/</c>).
    /// </summary>
    string TemporaryDirectory { get; }

    /// <summary>
    /// Ensures that the specified storage directory exists on disk.
    /// </summary>
    /// <param name="directoryPath">The absolute directory path to create if missing.</param>
    void EnsureDirectoryExists(string directoryPath);
}
