using System.Globalization;
using System.Text.Json;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using Microsoft.Data.Sqlite;

namespace MComic.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Implements <see cref="IComicLibraryRepository"/> backed by a local SQLite database,
/// persisting comic books, metadata, pages, reading progress, favorites, and collections transactionally.
/// </summary>
/// <param name="connectionFactory">The SQLite connection factory.</param>
/// <param name="databaseInitializer">The database initializer ensuring schema readiness.</param>
public sealed class SqliteComicLibraryRepository(
    ISqliteConnectionFactory connectionFactory,
    ISqliteDatabaseInitializer databaseInitializer) : IComicLibraryRepository
{
    /// <inheritdoc />
    public async Task<ComicBook?> GetComicByIdAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            const string sql = """
                SELECT
                    c.id,
                    c.title,
                    c.description,
                    c.content_provider_id,
                    c.content_resource_id,
                    c.content_source_uri,
                    c.cover_provider_id,
                    c.cover_resource_id,
                    c.cover_source_uri,
                    c.file_name,
                    c.format,
                    c.file_size_bytes,
                    c.content_type,
                    c.checksum,
                    c.declared_page_count,
                    c.series_id,
                    c.volume_number,
                    c.issue_number,
                    c.reading_order,
                    c.metadata_publisher,
                    c.metadata_published_date,
                    c.metadata_language,
                    c.metadata_summary,
                    c.metadata_writers_json,
                    c.metadata_artists_json,
                    c.metadata_genres_json,
                    c.metadata_tags_json,
                    c.is_favorite,
                    c.created_at,
                    c.updated_at
                FROM comics c
                WHERE c.id = $id;
                """;

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", comicId.Value);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var row = ReadComicRow(reader);
            await reader.CloseAsync().ConfigureAwait(false);

            var pages = await LoadPagesForComicAsync(connection, comicId, cancellationToken).ConfigureAwait(false);
            var progress = await LoadProgressForComicAsync(connection, comicId, cancellationToken).ConfigureAwait(false);

            return ReconstructComic(row, pages, progress);
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to retrieve comic '{comicId.Value}' from SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicBook>> GetAllComicsAsync(CancellationToken cancellationToken)
    {
        return await QueryComicsAsync(favoritesOnly: false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicBook>> GetFavoriteComicsAsync(CancellationToken cancellationToken)
    {
        return await QueryComicsAsync(favoritesOnly: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SaveComicAsync(ComicBook comic, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comic);
        cancellationToken.ThrowIfCancellationRequested();

        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            await using var transaction = (SqliteTransaction)await connection
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                await UpsertComicRowAsync(connection, transaction, comic, cancellationToken)
                    .ConfigureAwait(false);

                await SyncComicPagesAsync(connection, transaction, comic, cancellationToken)
                    .ConfigureAwait(false);

                await UpsertReadingProgressAsync(connection, transaction, comic.ReadingProgress, cancellationToken)
                    .ConfigureAwait(false);

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to save comic '{comic.Id.Value}' to SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <inheritdoc />
    public async Task<ComicCollection?> GetCollectionByIdAsync(
        CollectionId collectionId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            const string sql = """
                SELECT id, name, description, source_provider_id, source_resource_id, source_uri
                FROM collections
                WHERE id = $id;
                """;

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", collectionId.Value);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var collection = ReadCollectionHeader(reader);
            await reader.CloseAsync().ConfigureAwait(false);

            var comicIds = await LoadCollectionComicIdsAsync(connection, collectionId, cancellationToken)
                .ConfigureAwait(false);

            foreach (var comicId in comicIds)
            {
                collection.AddComic(comicId);
            }

            return collection;
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to retrieve collection '{collectionId.Value}' from SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicCollection>> GetCollectionsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            var collections = new List<ComicCollection>();
            var collectionsById = new Dictionary<string, ComicCollection>(StringComparer.Ordinal);

            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    SELECT id, name, description, source_provider_id, source_resource_id, source_uri
                    FROM collections
                    ORDER BY name COLLATE NOCASE, id;
                    """;

                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var collection = ReadCollectionHeader(reader);
                    collections.Add(collection);
                    collectionsById[collection.Id.Value] = collection;
                }
            }

            if (collections.Count == 0)
            {
                return collections.AsReadOnly();
            }

            await using (var membershipCommand = connection.CreateCommand())
            {
                membershipCommand.CommandText = """
                    SELECT collection_id, comic_id
                    FROM collection_comics
                    ORDER BY collection_id, sort_order;
                    """;

                await using var reader = await membershipCommand.ExecuteReaderAsync(cancellationToken)
                    .ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var collectionId = reader.GetString(0);
                    var comicId = ComicId.Create(reader.GetString(1));
                    if (collectionsById.TryGetValue(collectionId, out var collection))
                    {
                        collection.AddComic(comicId);
                    }
                }
            }

            return collections.AsReadOnly();
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to retrieve collections from SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <inheritdoc />
    public async Task SaveCollectionAsync(ComicCollection collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collection);
        cancellationToken.ThrowIfCancellationRequested();

        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            await using var transaction = (SqliteTransaction)await connection
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                await using (var upsertCommand = connection.CreateCommand())
                {
                    upsertCommand.Transaction = transaction;
                    upsertCommand.CommandText = """
                        INSERT INTO collections (
                            id,
                            name,
                            description,
                            source_provider_id,
                            source_resource_id,
                            source_uri
                        )
                        VALUES (
                            $id,
                            $name,
                            $description,
                            $source_provider_id,
                            $source_resource_id,
                            $source_uri
                        )
                        ON CONFLICT(id) DO UPDATE SET
                            name = excluded.name,
                            description = excluded.description,
                            source_provider_id = excluded.source_provider_id,
                            source_resource_id = excluded.source_resource_id,
                            source_uri = excluded.source_uri;
                        """;

                    upsertCommand.Parameters.AddWithValue("$id", collection.Id.Value);
                    upsertCommand.Parameters.AddWithValue("$name", collection.Name);
                    upsertCommand.Parameters.AddWithValue("$description", ToDbValue(collection.Description));
                    upsertCommand.Parameters.AddWithValue("$source_provider_id", ToDbValue(collection.SourceReference?.ProviderId));
                    upsertCommand.Parameters.AddWithValue("$source_resource_id", ToDbValue(collection.SourceReference?.ResourceId));
                    upsertCommand.Parameters.AddWithValue("$source_uri", ToDbValue(collection.SourceReference?.SourceUri?.AbsoluteUri));

                    await upsertCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await using (var deleteMembersCommand = connection.CreateCommand())
                {
                    deleteMembersCommand.Transaction = transaction;
                    deleteMembersCommand.CommandText = "DELETE FROM collection_comics WHERE collection_id = $collection_id;";
                    deleteMembersCommand.Parameters.AddWithValue("$collection_id", collection.Id.Value);
                    await deleteMembersCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                if (collection.ComicIds.Count > 0)
                {
                    await using var insertMemberCommand = connection.CreateCommand();
                    insertMemberCommand.Transaction = transaction;
                    insertMemberCommand.CommandText = """
                        INSERT INTO collection_comics (collection_id, comic_id, sort_order)
                        VALUES ($collection_id, $comic_id, $sort_order);
                        """;

                    var collectionIdParam = insertMemberCommand.Parameters.Add("$collection_id", SqliteType.Text);
                    var comicIdParam = insertMemberCommand.Parameters.Add("$comic_id", SqliteType.Text);
                    var sortOrderParam = insertMemberCommand.Parameters.Add("$sort_order", SqliteType.Integer);

                    collectionIdParam.Value = collection.Id.Value;

                    for (var index = 0; index < collection.ComicIds.Count; index++)
                    {
                        comicIdParam.Value = collection.ComicIds[index].Value;
                        sortOrderParam.Value = index;
                        await insertMemberCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to save collection '{collection.Id.Value}' to SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <summary>
    /// Queries either all comic books or only favorite comic books along with their pages and reading progress.
    /// </summary>
    /// <param name="favoritesOnly"><see langword="true"/> to return only favorite comics; otherwise, all comics.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A read-only list of reconstructed <see cref="ComicBook"/> entities.</returns>
    private async Task<IReadOnlyList<ComicBook>> QueryComicsAsync(
        bool favoritesOnly,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await databaseInitializer.EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);

            var rows = new List<ComicRow>();

            await using (var command = connection.CreateCommand())
            {
                var filterClause = favoritesOnly ? "WHERE c.is_favorite = 1" : string.Empty;
                command.CommandText = $"""
                    SELECT
                        c.id,
                        c.title,
                        c.description,
                        c.content_provider_id,
                        c.content_resource_id,
                        c.content_source_uri,
                        c.cover_provider_id,
                        c.cover_resource_id,
                        c.cover_source_uri,
                        c.file_name,
                        c.format,
                        c.file_size_bytes,
                        c.content_type,
                        c.checksum,
                        c.declared_page_count,
                        c.series_id,
                        c.volume_number,
                        c.issue_number,
                        c.reading_order,
                        c.metadata_publisher,
                        c.metadata_published_date,
                        c.metadata_language,
                        c.metadata_summary,
                        c.metadata_writers_json,
                        c.metadata_artists_json,
                        c.metadata_genres_json,
                        c.metadata_tags_json,
                        c.is_favorite,
                        c.created_at,
                        c.updated_at
                    FROM comics c
                    {filterClause}
                    ORDER BY c.title COLLATE NOCASE, c.id;
                    """;

                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add(ReadComicRow(reader));
                }
            }

            if (rows.Count == 0)
            {
                return Array.Empty<ComicBook>();
            }

            var pagesByComic = await LoadAllPagesAsync(connection, cancellationToken).ConfigureAwait(false);
            var progressByComic = await LoadAllReadingProgressAsync(connection, cancellationToken).ConfigureAwait(false);

            var comics = new List<ComicBook>(rows.Count);
            foreach (var row in rows)
            {
                pagesByComic.TryGetValue(row.Id, out var pages);
                progressByComic.TryGetValue(row.Id, out var progress);
                comics.Add(ReconstructComic(row, pages ?? [], progress));
            }

            return comics.AsReadOnly();
        }
        catch (PersistenceException)
        {
            throw;
        }
        catch (SqliteException ex)
        {
            throw new PersistenceException(
                $"Failed to query comics from SQLite (SQLite error {ex.SqliteErrorCode}).",
                ex);
        }
    }

    /// <summary>
    /// Inserts or updates the main row in the <c>comics</c> table without triggering cascading deletes.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active SQLite transaction.</param>
    /// <param name="comic">The comic book entity to persist.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous upsert.</returns>
    private static async Task UpsertComicRowAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO comics (
                id,
                title,
                description,
                content_provider_id,
                content_resource_id,
                content_source_uri,
                cover_provider_id,
                cover_resource_id,
                cover_source_uri,
                file_name,
                format,
                file_size_bytes,
                content_type,
                checksum,
                declared_page_count,
                series_id,
                volume_number,
                issue_number,
                reading_order,
                metadata_publisher,
                metadata_published_date,
                metadata_language,
                metadata_summary,
                metadata_writers_json,
                metadata_artists_json,
                metadata_genres_json,
                metadata_tags_json,
                is_favorite,
                created_at,
                updated_at
            )
            VALUES (
                $id,
                $title,
                $description,
                $content_provider_id,
                $content_resource_id,
                $content_source_uri,
                $cover_provider_id,
                $cover_resource_id,
                $cover_source_uri,
                $file_name,
                $format,
                $file_size_bytes,
                $content_type,
                $checksum,
                $declared_page_count,
                $series_id,
                $volume_number,
                $issue_number,
                $reading_order,
                $metadata_publisher,
                $metadata_published_date,
                $metadata_language,
                $metadata_summary,
                $metadata_writers_json,
                $metadata_artists_json,
                $metadata_genres_json,
                $metadata_tags_json,
                $is_favorite,
                $created_at,
                $updated_at
            )
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                description = excluded.description,
                content_provider_id = excluded.content_provider_id,
                content_resource_id = excluded.content_resource_id,
                content_source_uri = excluded.content_source_uri,
                cover_provider_id = excluded.cover_provider_id,
                cover_resource_id = excluded.cover_resource_id,
                cover_source_uri = excluded.cover_source_uri,
                file_name = excluded.file_name,
                format = excluded.format,
                file_size_bytes = excluded.file_size_bytes,
                content_type = excluded.content_type,
                checksum = excluded.checksum,
                declared_page_count = excluded.declared_page_count,
                series_id = excluded.series_id,
                volume_number = excluded.volume_number,
                issue_number = excluded.issue_number,
                reading_order = excluded.reading_order,
                metadata_publisher = excluded.metadata_publisher,
                metadata_published_date = excluded.metadata_published_date,
                metadata_language = excluded.metadata_language,
                metadata_summary = excluded.metadata_summary,
                metadata_writers_json = excluded.metadata_writers_json,
                metadata_artists_json = excluded.metadata_artists_json,
                metadata_genres_json = excluded.metadata_genres_json,
                metadata_tags_json = excluded.metadata_tags_json,
                is_favorite = excluded.is_favorite,
                created_at = excluded.created_at,
                updated_at = excluded.updated_at;
            """;

        command.Parameters.AddWithValue("$id", comic.Id.Value);
        command.Parameters.AddWithValue("$title", comic.Title);
        command.Parameters.AddWithValue("$description", ToDbValue(comic.Description));
        command.Parameters.AddWithValue("$content_provider_id", comic.ContentReference.ProviderId);
        command.Parameters.AddWithValue("$content_resource_id", comic.ContentReference.ResourceId);
        command.Parameters.AddWithValue("$content_source_uri", ToDbValue(comic.ContentReference.SourceUri?.AbsoluteUri));
        command.Parameters.AddWithValue("$cover_provider_id", ToDbValue(comic.CoverReference?.ProviderId));
        command.Parameters.AddWithValue("$cover_resource_id", ToDbValue(comic.CoverReference?.ResourceId));
        command.Parameters.AddWithValue("$cover_source_uri", ToDbValue(comic.CoverReference?.SourceUri?.AbsoluteUri));
        command.Parameters.AddWithValue("$file_name", comic.FileInfo.FileName);
        command.Parameters.AddWithValue("$format", (int)comic.FileInfo.Format);
        command.Parameters.AddWithValue("$file_size_bytes", ToDbValue(comic.FileInfo.FileSizeBytes));
        command.Parameters.AddWithValue("$content_type", ToDbValue(comic.FileInfo.ContentType));
        command.Parameters.AddWithValue("$checksum", ToDbValue(comic.FileInfo.Checksum));
        command.Parameters.AddWithValue("$declared_page_count", comic.PageCount);
        command.Parameters.AddWithValue("$series_id", ToDbValue(comic.SeriesId?.Value));
        command.Parameters.AddWithValue("$volume_number", ToDbValue(comic.VolumeNumber));
        command.Parameters.AddWithValue("$issue_number", ToDbValue(comic.IssueNumber));
        command.Parameters.AddWithValue("$reading_order", ToDbValue(comic.ReadingOrder));
        command.Parameters.AddWithValue("$metadata_publisher", ToDbValue(comic.Metadata.Publisher));
        command.Parameters.AddWithValue(
            "$metadata_published_date",
            ToDbValue(comic.Metadata.PublishedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        command.Parameters.AddWithValue("$metadata_language", ToDbValue(comic.Metadata.Language));
        command.Parameters.AddWithValue("$metadata_summary", ToDbValue(comic.Metadata.Summary));
        command.Parameters.AddWithValue("$metadata_writers_json", JsonSerializer.Serialize(comic.Metadata.Writers));
        command.Parameters.AddWithValue("$metadata_artists_json", JsonSerializer.Serialize(comic.Metadata.Artists));
        command.Parameters.AddWithValue("$metadata_genres_json", JsonSerializer.Serialize(comic.Metadata.Genres));
        command.Parameters.AddWithValue("$metadata_tags_json", JsonSerializer.Serialize(comic.Metadata.Tags));
        command.Parameters.AddWithValue("$is_favorite", comic.IsFavorite ? 1 : 0);
        command.Parameters.AddWithValue("$created_at", comic.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated_at", comic.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Synchronizes the ordered <c>comic_pages</c> rows for a comic book inside an active transaction.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active SQLite transaction.</param>
    /// <param name="comic">The comic book whose pages are being synchronized.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous synchronization.</returns>
    private static async Task SyncComicPagesAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        await using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM comic_pages WHERE comic_id = $comic_id;";
            deleteCommand.Parameters.AddWithValue("$comic_id", comic.Id.Value);
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        if (comic.Pages.Count == 0)
        {
            return;
        }

        await using var insertCommand = connection.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = """
            INSERT INTO comic_pages (
                comic_id,
                page_index,
                resource_key,
                width,
                height,
                external_provider_id,
                external_resource_id,
                external_source_uri
            )
            VALUES (
                $comic_id,
                $page_index,
                $resource_key,
                $width,
                $height,
                $external_provider_id,
                $external_resource_id,
                $external_source_uri
            );
            """;

        var comicIdParam = insertCommand.Parameters.Add("$comic_id", SqliteType.Text);
        var pageIndexParam = insertCommand.Parameters.Add("$page_index", SqliteType.Integer);
        var resourceKeyParam = insertCommand.Parameters.Add("$resource_key", SqliteType.Text);
        var widthParam = insertCommand.Parameters.Add("$width", SqliteType.Integer);
        var heightParam = insertCommand.Parameters.Add("$height", SqliteType.Integer);
        var extProviderParam = insertCommand.Parameters.Add("$external_provider_id", SqliteType.Text);
        var extResourceParam = insertCommand.Parameters.Add("$external_resource_id", SqliteType.Text);
        var extUriParam = insertCommand.Parameters.Add("$external_source_uri", SqliteType.Text);

        comicIdParam.Value = comic.Id.Value;

        foreach (var page in comic.Pages)
        {
            pageIndexParam.Value = page.Index;
            resourceKeyParam.Value = page.ResourceKey;
            widthParam.Value = ToDbValue(page.Width);
            heightParam.Value = ToDbValue(page.Height);
            extProviderParam.Value = ToDbValue(page.ExternalReference?.ProviderId);
            extResourceParam.Value = ToDbValue(page.ExternalReference?.ResourceId);
            extUriParam.Value = ToDbValue(page.ExternalReference?.SourceUri?.AbsoluteUri);

            await insertCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Inserts or updates a <see cref="ReadingProgress"/> row inside an active SQLite transaction.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="transaction">The active SQLite transaction.</param>
    /// <param name="progress">The reading progress snapshot to persist.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous upsert.</returns>
    internal static async Task UpsertReadingProgressAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        ReadingProgress progress,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO reading_progress (
                comic_id,
                total_pages,
                current_page_index,
                last_position,
                reading_direction,
                is_completed,
                has_started,
                last_updated_at
            )
            VALUES (
                $comic_id,
                $total_pages,
                $current_page_index,
                $last_position,
                $reading_direction,
                $is_completed,
                $has_started,
                $last_updated_at
            )
            ON CONFLICT(comic_id) DO UPDATE SET
                total_pages = excluded.total_pages,
                current_page_index = excluded.current_page_index,
                last_position = excluded.last_position,
                reading_direction = excluded.reading_direction,
                is_completed = excluded.is_completed,
                has_started = excluded.has_started,
                last_updated_at = excluded.last_updated_at;
            """;

        command.Parameters.AddWithValue("$comic_id", progress.ComicId.Value);
        command.Parameters.AddWithValue("$total_pages", progress.TotalPages);
        command.Parameters.AddWithValue("$current_page_index", progress.CurrentPageIndex);
        command.Parameters.AddWithValue("$last_position", progress.LastPosition);
        command.Parameters.AddWithValue("$reading_direction", (int)progress.ReadingDirection);
        command.Parameters.AddWithValue("$is_completed", progress.IsCompleted ? 1 : 0);
        command.Parameters.AddWithValue("$has_started", progress.HasStarted ? 1 : 0);
        command.Parameters.AddWithValue("$last_updated_at", progress.LastUpdatedAt.ToString("O", CultureInfo.InvariantCulture));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the ordered pages for a single comic book.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The ordered list of <see cref="ComicPage"/> objects.</returns>
    private static async Task<IReadOnlyList<ComicPage>> LoadPagesForComicAsync(
        SqliteConnection connection,
        ComicId comicId,
        CancellationToken cancellationToken)
    {
        var pages = new List<ComicPage>();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT page_index, resource_key, width, height, external_provider_id, external_resource_id, external_source_uri
            FROM comic_pages
            WHERE comic_id = $comic_id
            ORDER BY page_index;
            """;
        command.Parameters.AddWithValue("$comic_id", comicId.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            pages.Add(ReadComicPage(reader, startOrdinal: 0));
        }

        return pages.AsReadOnly();
    }

    /// <summary>
    /// Loads all comic pages grouped by comic identifier.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A dictionary mapping comic identifiers to ordered page lists.</returns>
    private static async Task<Dictionary<string, List<ComicPage>>> LoadAllPagesAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, List<ComicPage>>(StringComparer.Ordinal);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT comic_id, page_index, resource_key, width, height, external_provider_id, external_resource_id, external_source_uri
            FROM comic_pages
            ORDER BY comic_id, page_index;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var comicId = reader.GetString(0);
            if (!result.TryGetValue(comicId, out var list))
            {
                list = [];
                result[comicId] = list;
            }

            list.Add(ReadComicPage(reader, startOrdinal: 1));
        }

        return result;
    }

    /// <summary>
    /// Loads the reading progress row for a single comic book if present.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The <see cref="ReadingProgress"/> if present; otherwise, <see langword="null"/>.</returns>
    internal static async Task<ReadingProgress?> LoadProgressForComicAsync(
        SqliteConnection connection,
        ComicId comicId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT comic_id, total_pages, current_page_index, last_position, reading_direction, is_completed, has_started, last_updated_at
            FROM reading_progress
            WHERE comic_id = $comic_id;
            """;
        command.Parameters.AddWithValue("$comic_id", comicId.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadReadingProgress(reader);
    }

    /// <summary>
    /// Loads all reading progress records keyed by comic identifier.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A dictionary mapping comic identifiers to reading progress snapshots.</returns>
    private static async Task<Dictionary<string, ReadingProgress>> LoadAllReadingProgressAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ReadingProgress>(StringComparer.Ordinal);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT comic_id, total_pages, current_page_index, last_position, reading_direction, is_completed, has_started, last_updated_at
            FROM reading_progress;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var progress = ReadReadingProgress(reader);
            result[progress.ComicId.Value] = progress;
        }

        return result;
    }

    /// <summary>
    /// Loads ordered comic identifiers belonging to a specific collection.
    /// </summary>
    /// <param name="connection">The open SQLite connection.</param>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The ordered list of comic identifiers.</returns>
    private static async Task<IReadOnlyList<ComicId>> LoadCollectionComicIdsAsync(
        SqliteConnection connection,
        CollectionId collectionId,
        CancellationToken cancellationToken)
    {
        var ids = new List<ComicId>();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT comic_id
            FROM collection_comics
            WHERE collection_id = $collection_id
            ORDER BY sort_order;
            """;
        command.Parameters.AddWithValue("$collection_id", collectionId.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            ids.Add(ComicId.Create(reader.GetString(0)));
        }

        return ids.AsReadOnly();
    }

    /// <summary>
    /// Reads a <see cref="ComicCollection"/> header row from the active data reader.
    /// </summary>
    /// <param name="reader">The active SQLite data reader.</param>
    /// <returns>A reconstructed <see cref="ComicCollection"/> without its member IDs populated yet.</returns>
    private static ComicCollection ReadCollectionHeader(SqliteDataReader reader)
    {
        var id = CollectionId.Create(reader.GetString(0));
        var name = reader.GetString(1);
        var description = GetNullableString(reader, 2);
        var sourceProviderId = GetNullableString(reader, 3);
        var sourceResourceId = GetNullableString(reader, 4);
        var sourceUri = ParseOptionalUri(GetNullableString(reader, 5));

        ProviderContentReference? sourceReference = null;
        if (sourceProviderId is not null && sourceResourceId is not null)
        {
            sourceReference = new ProviderContentReference(sourceProviderId, sourceResourceId, sourceUri);
        }

        return new ComicCollection(id, name, description, sourceReference);
    }

    /// <summary>
    /// Reads a <see cref="ComicPage"/> from the active data reader starting at <paramref name="startOrdinal"/>.
    /// </summary>
    /// <param name="reader">The active SQLite data reader.</param>
    /// <param name="startOrdinal">The column ordinal of <c>page_index</c>.</param>
    /// <returns>The reconstructed <see cref="ComicPage"/>.</returns>
    private static ComicPage ReadComicPage(SqliteDataReader reader, int startOrdinal)
    {
        var index = reader.GetInt32(startOrdinal);
        var resourceKey = reader.GetString(startOrdinal + 1);
        var width = GetNullableInt32(reader, startOrdinal + 2);
        var height = GetNullableInt32(reader, startOrdinal + 3);
        var extProviderId = GetNullableString(reader, startOrdinal + 4);
        var extResourceId = GetNullableString(reader, startOrdinal + 5);
        var extUri = ParseOptionalUri(GetNullableString(reader, startOrdinal + 6));

        ProviderContentReference? externalRef = null;
        if (extProviderId is not null && extResourceId is not null)
        {
            externalRef = new ProviderContentReference(extProviderId, extResourceId, extUri);
        }

        return new ComicPage(index, resourceKey, width, height, externalRef);
    }

    /// <summary>
    /// Reads a <see cref="ReadingProgress"/> row from the active data reader.
    /// </summary>
    /// <param name="reader">The active SQLite data reader.</param>
    /// <returns>The reconstructed <see cref="ReadingProgress"/>.</returns>
    private static ReadingProgress ReadReadingProgress(SqliteDataReader reader)
    {
        var comicId = ComicId.Create(reader.GetString(0));
        var totalPages = reader.GetInt32(1);
        var currentPageIndex = reader.GetInt32(2);
        var lastPosition = reader.GetDouble(3);
        var readingDirection = (ReadingDirection)reader.GetInt32(4);
        var isCompleted = reader.GetInt32(5) != 0;
        var hasStarted = reader.GetInt32(6) != 0;
        var lastUpdatedAt = DateTimeOffset.Parse(
            reader.GetString(7),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);

        return new ReadingProgress(
            comicId,
            totalPages,
            currentPageIndex,
            lastPosition,
            readingDirection,
            isCompleted,
            hasStarted,
            lastUpdatedAt);
    }

    /// <summary>
    /// Reads a full row from the <c>comics</c> table into an intermediate record.
    /// </summary>
    /// <param name="reader">The active SQLite data reader.</param>
    /// <returns>The populated <see cref="ComicRow"/>.</returns>
    private static ComicRow ReadComicRow(SqliteDataReader reader)
    {
        return new ComicRow(
            Id: reader.GetString(0),
            Title: reader.GetString(1),
            Description: GetNullableString(reader, 2),
            ContentProviderId: reader.GetString(3),
            ContentResourceId: reader.GetString(4),
            ContentSourceUri: GetNullableString(reader, 5),
            CoverProviderId: GetNullableString(reader, 6),
            CoverResourceId: GetNullableString(reader, 7),
            CoverSourceUri: GetNullableString(reader, 8),
            FileName: reader.GetString(9),
            Format: (ComicFormat)reader.GetInt32(10),
            FileSizeBytes: GetNullableInt64(reader, 11),
            ContentType: GetNullableString(reader, 12),
            Checksum: GetNullableString(reader, 13),
            DeclaredPageCount: reader.GetInt32(14),
            SeriesId: GetNullableString(reader, 15),
            VolumeNumber: GetNullableInt32(reader, 16),
            IssueNumber: GetNullableString(reader, 17),
            ReadingOrder: GetNullableInt32(reader, 18),
            MetadataPublisher: GetNullableString(reader, 19),
            MetadataPublishedDate: GetNullableString(reader, 20),
            MetadataLanguage: GetNullableString(reader, 21),
            MetadataSummary: GetNullableString(reader, 22),
            MetadataWritersJson: reader.GetString(23),
            MetadataArtistsJson: reader.GetString(24),
            MetadataGenresJson: reader.GetString(25),
            MetadataTagsJson: reader.GetString(26),
            IsFavorite: reader.GetInt32(27) != 0,
            CreatedAt: DateTimeOffset.Parse(reader.GetString(28), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            UpdatedAt: DateTimeOffset.Parse(reader.GetString(29), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    /// <summary>
    /// Reconstructs a <see cref="ComicBook"/> aggregate from persisted row, page, and reading progress data.
    /// </summary>
    /// <param name="row">The persisted comic row.</param>
    /// <param name="pages">The persisted pages for the comic.</param>
    /// <param name="progress">The persisted reading progress, if available.</param>
    /// <returns>A fully reconstructed <see cref="ComicBook"/>.</returns>
    private static ComicBook ReconstructComic(
        ComicRow row,
        IReadOnlyList<ComicPage> pages,
        ReadingProgress? progress)
    {
        var contentRef = new ProviderContentReference(
            row.ContentProviderId,
            row.ContentResourceId,
            ParseOptionalUri(row.ContentSourceUri));

        ProviderContentReference? coverRef = null;
        if (row.CoverProviderId is not null && row.CoverResourceId is not null)
        {
            coverRef = new ProviderContentReference(
                row.CoverProviderId,
                row.CoverResourceId,
                ParseOptionalUri(row.CoverSourceUri));
        }

        var fileInfo = new ComicFileInfo(
            row.FileName,
            row.Format,
            row.FileSizeBytes,
            row.ContentType,
            row.Checksum);

        DateOnly? publishedDate = string.IsNullOrWhiteSpace(row.MetadataPublishedDate)
            ? null
            : DateOnly.ParseExact(row.MetadataPublishedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        var metadata = new ComicMetadata(
            writers: DeserializeStringList(row.MetadataWritersJson),
            artists: DeserializeStringList(row.MetadataArtistsJson),
            publisher: row.MetadataPublisher,
            publishedDate: publishedDate,
            language: row.MetadataLanguage,
            summary: row.MetadataSummary,
            genres: DeserializeStringList(row.MetadataGenresJson),
            tags: DeserializeStringList(row.MetadataTagsJson));

        var comic = new ComicBook(
            ComicId.Create(row.Id),
            row.Title,
            contentRef,
            fileInfo,
            row.CreatedAt,
            row.Description,
            coverRef,
            row.DeclaredPageCount,
            metadata);

        if (row.SeriesId is not null)
        {
            comic.AssignToSeries(
                SeriesId.Create(row.SeriesId),
                row.VolumeNumber,
                row.IssueNumber,
                row.ReadingOrder,
                row.UpdatedAt);
        }

        if (pages.Count > 0)
        {
            comic.SetPages(pages, row.UpdatedAt);
        }

        if (row.IsFavorite)
        {
            comic.SetFavorite(true, row.UpdatedAt);
        }

        if (progress is not null)
        {
            comic.RestoreReadingProgress(progress, progress.LastUpdatedAt);
        }

        if (comic.UpdatedAt != row.UpdatedAt)
        {
            comic.UpdateDetails(comic.Title, comic.Description, row.UpdatedAt);
        }

        return comic;
    }

    /// <summary>
    /// Deserializes a JSON string array into a list of strings.
    /// </summary>
    /// <param name="json">The JSON array string.</param>
    /// <returns>The deserialized string sequence, or an empty array when empty.</returns>
    private static IReadOnlyList<string> DeserializeStringList(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<string>();
        }

        return JsonSerializer.Deserialize<List<string>>(json) ?? [];
    }

    /// <summary>
    /// Parses an optional absolute URI string.
    /// </summary>
    /// <param name="value">The optional URI string.</param>
    /// <returns>The parsed <see cref="Uri"/>, or <see langword="null"/> when empty.</returns>
    private static Uri? ParseOptionalUri(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : new Uri(value, UriKind.Absolute);
    }

    /// <summary>
    /// Reads a nullable string column from the data reader.
    /// </summary>
    /// <param name="reader">The active data reader.</param>
    /// <param name="ordinal">The column ordinal.</param>
    /// <returns>The string value or <see langword="null"/>.</returns>
    private static string? GetNullableString(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    /// <summary>
    /// Reads a nullable 32-bit integer column from the data reader.
    /// </summary>
    /// <param name="reader">The active data reader.</param>
    /// <param name="ordinal">The column ordinal.</param>
    /// <returns>The integer value or <see langword="null"/>.</returns>
    private static int? GetNullableInt32(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }

    /// <summary>
    /// Reads a nullable 64-bit integer column from the data reader.
    /// </summary>
    /// <param name="reader">The active data reader.</param>
    /// <param name="ordinal">The column ordinal.</param>
    /// <returns>The 64-bit integer value or <see langword="null"/>.</returns>
    private static long? GetNullableInt64(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);
    }

    /// <summary>
    /// Converts a nullable value into a SQLite parameter value (<see cref="DBNull.Value"/> when null).
    /// </summary>
    /// <param name="value">The optional value.</param>
    /// <returns>The non-null value or <see cref="DBNull.Value"/>.</returns>
    private static object ToDbValue(object? value) => value ?? DBNull.Value;

    /// <summary>
    /// Represents a raw database row read from the <c>comics</c> table prior to aggregate reconstruction.
    /// </summary>
    /// <param name="Id">The comic identifier.</param>
    /// <param name="Title">The comic title.</param>
    /// <param name="Description">The optional comic description.</param>
    /// <param name="ContentProviderId">The content provider identifier.</param>
    /// <param name="ContentResourceId">The content resource identifier.</param>
    /// <param name="ContentSourceUri">The optional content source URI.</param>
    /// <param name="CoverProviderId">The optional cover provider identifier.</param>
    /// <param name="CoverResourceId">The optional cover resource identifier.</param>
    /// <param name="CoverSourceUri">The optional cover source URI.</param>
    /// <param name="FileName">The original file name.</param>
    /// <param name="Format">The comic format.</param>
    /// <param name="FileSizeBytes">The optional file size in bytes.</param>
    /// <param name="ContentType">The optional MIME content type.</param>
    /// <param name="Checksum">The optional integrity checksum.</param>
    /// <param name="DeclaredPageCount">The declared page count.</param>
    /// <param name="SeriesId">The optional series identifier.</param>
    /// <param name="VolumeNumber">The optional volume number.</param>
    /// <param name="IssueNumber">The optional issue number.</param>
    /// <param name="ReadingOrder">The optional reading order.</param>
    /// <param name="MetadataPublisher">The optional publisher name.</param>
    /// <param name="MetadataPublishedDate">The optional publication date string.</param>
    /// <param name="MetadataLanguage">The optional language code.</param>
    /// <param name="MetadataSummary">The optional editorial summary.</param>
    /// <param name="MetadataWritersJson">The JSON-serialized writers array.</param>
    /// <param name="MetadataArtistsJson">The JSON-serialized artists array.</param>
    /// <param name="MetadataGenresJson">The JSON-serialized genres array.</param>
    /// <param name="MetadataTagsJson">The JSON-serialized tags array.</param>
    /// <param name="IsFavorite">Whether the comic is marked as a favorite.</param>
    /// <param name="CreatedAt">The creation timestamp.</param>
    /// <param name="UpdatedAt">The last update timestamp.</param>
    private sealed record ComicRow(
        string Id,
        string Title,
        string? Description,
        string ContentProviderId,
        string ContentResourceId,
        string? ContentSourceUri,
        string? CoverProviderId,
        string? CoverResourceId,
        string? CoverSourceUri,
        string FileName,
        ComicFormat Format,
        long? FileSizeBytes,
        string? ContentType,
        string? Checksum,
        int DeclaredPageCount,
        string? SeriesId,
        int? VolumeNumber,
        string? IssueNumber,
        int? ReadingOrder,
        string? MetadataPublisher,
        string? MetadataPublishedDate,
        string? MetadataLanguage,
        string? MetadataSummary,
        string MetadataWritersJson,
        string MetadataArtistsJson,
        string MetadataGenresJson,
        string MetadataTagsJson,
        bool IsFavorite,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);
}
