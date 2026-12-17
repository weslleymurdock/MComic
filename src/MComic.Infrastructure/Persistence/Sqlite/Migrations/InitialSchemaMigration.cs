using Microsoft.Data.Sqlite;

namespace MComic.Infrastructure.Persistence.Sqlite.Migrations;

/// <summary>
/// Schema migration version 1 creating the initial MComic local library, collection, page,
/// and reading progress tables.
/// </summary>
public sealed class InitialSchemaMigration : ISqliteSchemaMigration
{
    /// <summary>
    /// The SQL script creating the initial MComic SQLite schema.
    /// </summary>
    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS schema_migrations (
            version INTEGER PRIMARY KEY,
            description TEXT NOT NULL,
            applied_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS comics (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            description TEXT NULL,
            content_provider_id TEXT NOT NULL,
            content_resource_id TEXT NOT NULL,
            content_source_uri TEXT NULL,
            cover_provider_id TEXT NULL,
            cover_resource_id TEXT NULL,
            cover_source_uri TEXT NULL,
            file_name TEXT NOT NULL,
            format INTEGER NOT NULL,
            file_size_bytes INTEGER NULL,
            content_type TEXT NULL,
            checksum TEXT NULL,
            declared_page_count INTEGER NOT NULL,
            series_id TEXT NULL,
            volume_number INTEGER NULL,
            issue_number TEXT NULL,
            reading_order INTEGER NULL,
            metadata_publisher TEXT NULL,
            metadata_published_date TEXT NULL,
            metadata_language TEXT NULL,
            metadata_summary TEXT NULL,
            metadata_writers_json TEXT NOT NULL,
            metadata_artists_json TEXT NOT NULL,
            metadata_genres_json TEXT NOT NULL,
            metadata_tags_json TEXT NOT NULL,
            is_favorite INTEGER NOT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_comics_is_favorite
            ON comics (is_favorite);

        CREATE INDEX IF NOT EXISTS ix_comics_provider_resource
            ON comics (content_provider_id, content_resource_id);

        CREATE INDEX IF NOT EXISTS ix_comics_series_id
            ON comics (series_id);

        CREATE TABLE IF NOT EXISTS comic_pages (
            comic_id TEXT NOT NULL,
            page_index INTEGER NOT NULL,
            resource_key TEXT NOT NULL,
            width INTEGER NULL,
            height INTEGER NULL,
            external_provider_id TEXT NULL,
            external_resource_id TEXT NULL,
            external_source_uri TEXT NULL,
            PRIMARY KEY (comic_id, page_index),
            FOREIGN KEY (comic_id) REFERENCES comics (id) ON DELETE CASCADE
        );

        CREATE TABLE IF NOT EXISTS collections (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            description TEXT NULL,
            source_provider_id TEXT NULL,
            source_resource_id TEXT NULL,
            source_uri TEXT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_collections_source_reference
            ON collections (source_provider_id, source_resource_id);

        CREATE TABLE IF NOT EXISTS collection_comics (
            collection_id TEXT NOT NULL,
            comic_id TEXT NOT NULL,
            sort_order INTEGER NOT NULL,
            PRIMARY KEY (collection_id, comic_id),
            FOREIGN KEY (collection_id) REFERENCES collections (id) ON DELETE CASCADE
        );

        CREATE INDEX IF NOT EXISTS ix_collection_comics_comic_id
            ON collection_comics (comic_id);

        CREATE TABLE IF NOT EXISTS reading_progress (
            comic_id TEXT PRIMARY KEY,
            total_pages INTEGER NOT NULL,
            current_page_index INTEGER NOT NULL,
            last_position REAL NOT NULL,
            reading_direction INTEGER NOT NULL,
            is_completed INTEGER NOT NULL,
            has_started INTEGER NOT NULL,
            last_updated_at TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_reading_progress_last_updated_at
            ON reading_progress (last_updated_at);
        """;

    /// <inheritdoc />
    public int TargetVersion => 1;

    /// <inheritdoc />
    public string Description => "Create initial local library, collections, comic pages, and reading progress schema.";

    /// <inheritdoc />
    public async Task ApplyAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        cancellationToken.ThrowIfCancellationRequested();

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SchemaSql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
