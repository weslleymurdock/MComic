using MComic.Application.Abstractions.Persistence;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using Microsoft.Data.Sqlite;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Implements <see cref="IReadingProgressRepository"/> backed by the local SQLite database.
/// </summary>
/// <param name="connectionFactory">The SQLite connection factory.</param>
/// <param name="databaseInitializer">The database initializer ensuring schema readiness.</param>
public sealed class SqliteReadingProgressRepository(
    ISqliteConnectionFactory connectionFactory,
    ISqliteDatabaseInitializer databaseInitializer) : IReadingProgressRepository
{
    /// <inheritdoc />
    public async Task<ReadingProgress?> GetByComicIdAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            return await SqliteComicLibraryRepository
                .LoadProgressForComicAsync(connection, comicId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to retrieve reading progress for comic '{comicId.Value}' from SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(ReadingProgress progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();

        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            await SqliteComicLibraryRepository
                .UpsertReadingProgressAsync(connection, transaction: null, progress, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to save reading progress for comic '{progress.ComicId.Value}' to SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }
}
