using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Infrastructure.Persistence.Sqlite;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Storage;

/// <summary>
/// Resolves MComic's logical storage directories from <see cref="IApplicationStoragePaths"/>
/// without referencing platform-specific UI frameworks.
/// </summary>
/// <param name="applicationStoragePaths">The platform-provided application data and cache paths.</param>
/// <param name="persistenceOptions">The SQLite persistence options providing the database file name.</param>
public sealed class StorageDirectoryResolver(
    IApplicationStoragePaths applicationStoragePaths,
    IOptions<SqlitePersistenceOptions> persistenceOptions) : IStorageDirectoryResolver
{
    /// <summary>
    /// Holds the validated, normalized root application data directory.
    /// </summary>
    private readonly string _appDataDirectory = ValidateDirectoryPath(
        applicationStoragePaths?.AppDataDirectory,
        nameof(IApplicationStoragePaths.AppDataDirectory));

    /// <summary>
    /// Holds the validated, normalized root cache directory.
    /// </summary>
    private readonly string _cacheDirectory = ValidateDirectoryPath(
        applicationStoragePaths?.CacheDirectory,
        nameof(IApplicationStoragePaths.CacheDirectory));

    /// <summary>
    /// Holds the validated SQLite database file name.
    /// </summary>
    private readonly string _databaseFileName = ValidateDatabaseFileName(
        persistenceOptions?.Value.DatabaseFileName);

    /// <inheritdoc />
    public string AppDataDirectory => _appDataDirectory;

    /// <inheritdoc />
    public string CacheDirectory => _cacheDirectory;

    /// <inheritdoc />
    public string DatabaseDirectory => Path.Combine(_appDataDirectory, "Database");

    /// <inheritdoc />
    public string DatabaseFilePath => Path.Combine(DatabaseDirectory, _databaseFileName);

    /// <inheritdoc />
    public string LibraryDirectory => Path.Combine(_appDataDirectory, "Library");

    /// <inheritdoc />
    public string ComicsDirectory => Path.Combine(LibraryDirectory, "Comics");

    /// <inheritdoc />
    public string CoversDirectory => Path.Combine(LibraryDirectory, "Covers");

    /// <inheritdoc />
    public string CachePagesDirectory => Path.Combine(_cacheDirectory, "Pages");

    /// <inheritdoc />
    public string CacheThumbnailsDirectory => Path.Combine(_cacheDirectory, "Thumbnails");

    /// <inheritdoc />
    public string TemporaryDirectory => Path.Combine(_appDataDirectory, "Temporary");

    /// <inheritdoc />
    public void EnsureDirectoryExists(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ValidationException("Storage directory path cannot be null, empty, or whitespace.");
        }

        Directory.CreateDirectory(directoryPath);
    }

    /// <summary>
    /// Validates and normalizes a platform-provided root directory path.
    /// </summary>
    /// <param name="path">The directory path to validate.</param>
    /// <param name="parameterName">The name of the path property being validated.</param>
    /// <returns>The normalized absolute directory path.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="path"/> is null, empty, or whitespace.</exception>
    private static string ValidateDirectoryPath(string? path, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ValidationException($"{parameterName} cannot be null, empty, or whitespace.");
        }

        return Path.GetFullPath(path.Trim());
    }

    /// <summary>
    /// Validates that the configured SQLite database file name is safe and contains no path traversal segments.
    /// </summary>
    /// <param name="fileName">The configured database file name.</param>
    /// <returns>The validated database file name.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="fileName"/> is invalid or contains path separators.</exception>
    private static string ValidateDatabaseFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return SqlitePersistenceOptions.DefaultDatabaseFileName;
        }

        var trimmed = fileName.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal) ||
            trimmed.Contains('/') ||
            trimmed.Contains('\\') ||
            !string.Equals(Path.GetFileName(trimmed), trimmed, StringComparison.Ordinal))
        {
            throw new ValidationException(
                "DatabaseFileName must be a plain file name without directory separators or traversal segments.");
        }

        return trimmed;
    }
}
