# Local Persistence and Offline Library (Stage 03)

## 1. SQLite Library Selection and Compatibility

MComic uses **`Microsoft.Data.Sqlite` `11.0.1`** (centrally managed in `Directory.Packages.props`), validated against the official NuGet flat-container API (`https://api.nuget.org/v3-flatcontainer/microsoft.data.sqlite/index.json`).

### Why `Microsoft.Data.Sqlite`

- **First-party .NET 11 alignment:** Version `11.0.1` matches the repository's `Microsoft.Extensions.*` `11.0.1` packages and targets `net10.0`, providing full compatibility with `net11.0` and all .NET MAUI 11 target frameworks (`net11.0-windows10.0.19041.0`, `net11.0-android`, `net11.0-ios`, `net11.0-maccatalyst`).
- **Cross-platform native SQLite bundle:** Transitively brings `Microsoft.Data.Sqlite.Core` `11.0.1` and `SQLitePCLRaw.bundle_e_sqlite3` `3.0.5`, supplying native `e_sqlite3` binaries across Windows, Android, iOS, Mac Catalyst, macOS, and Linux.
- **MIT license & active maintenance:** Officially maintained by Microsoft under the MIT license.
- **Explicit async, cancellation, and transaction control:** Supports `async`/`await` with `CancellationToken` propagation, parameterized SQL, explicit transactions, `PRAGMA foreign_keys = ON`, `PRAGMA user_version`, `PRAGMA quick_check`, and `PRAGMA journal_mode = WAL`.

---

## 2. Database Schema (Version 1)

The SQLite database is stored at `{AppDataDirectory}/Database/mcomic.db` and created by `InitialSchemaMigration` (version `1`):

| Table | Primary Key | Purpose |
|---|---|---|
| `schema_migrations` | `version` | Audit log of applied schema migration versions, descriptions, and UTC timestamps. |
| `comics` | `id` | Persists `ComicBook` metadata, provider content/cover references, `ComicFileInfo`, series placement, JSON-serialized metadata lists (`writers`, `artists`, `genres`, `tags`), `is_favorite`, `created_at`, and `updated_at`. |
| `comic_pages` | `(comic_id, page_index)` | Persists ordered `ComicPage` rows with optional dimensions and external provider references (`FOREIGN KEY (comic_id) REFERENCES comics(id) ON DELETE CASCADE`). |
| `collections` | `id` | Persists `ComicCollection` headers and optional provider `SourceReference`. |
| `collection_comics` | `(collection_id, comic_id)` | Persists ordered collection memberships (`sort_order`) with `FOREIGN KEY (collection_id) REFERENCES collections(id) ON DELETE CASCADE`. |
| `reading_progress` | `comic_id` | Persists `ReadingProgress` (`total_pages`, `current_page_index`, `last_position`, `reading_direction`, `is_completed`, `has_started`, `last_updated_at`). |

### Consistency & Relationship Preservation

- All comic and collection saves execute inside explicit `SqliteTransaction` scopes.
- Comic and collection updates use `INSERT ... ON CONFLICT(id) DO UPDATE SET ...` rather than `INSERT OR REPLACE`, ensuring that updating an existing comic never triggers cascading deletes on related `collection_comics`, `comic_pages`, or `reading_progress` rows.
- Provider-specific DTOs (such as Google Drive API payloads) are never persisted; only provider-independent domain models and `ProviderContentReference` values are stored.

---

## 3. Schema Versioning and Error Handling Strategy

Database initialization is coordinated by `ISqliteDatabaseInitializer` (`SqliteDatabaseInitializer`):

1. **Thread-safe single initialization:** Uses a `SemaphoreSlim` with a volatile completion guard so concurrent repository calls never race during startup.
2. **Integrity verification:** Executes `PRAGMA quick_check(1)` before queries or migrations.
3. **Version validation (`PRAGMA user_version`):**
   - If `user_version == LatestSchemaVersion`, initialization completes immediately.
   - If `user_version < LatestSchemaVersion`, pending `ISqliteSchemaMigration` instances are executed sequentially in ascending `TargetVersion` order, each inside its own `SqliteTransaction` that updates both `schema_migrations` and `PRAGMA user_version`. A failed migration rolls back atomically.
   - If `user_version > LatestSchemaVersion` or negative, `PersistenceException` is thrown explicitly—the database is never downgraded, overwritten, or wiped.
4. **Corruption handling:** Non-SQLite or corrupted database files throw `PersistenceException` with diagnostic context while preserving the existing file on disk so user data is never silently discarded.

---

## 4. Platform-Independent Storage Path Resolution

`MComic.Infrastructure` targets `net11.0` and does **not** reference .NET MAUI. Layer responsibilities are separated as follows:

- **`MComic.Application`** defines `IApplicationStoragePaths` (`AppDataDirectory`, `CacheDirectory`).
- **`MComic.App` (`src/MComic`)** provides `MauiApplicationStoragePaths`, delegating to `FileSystem.Current.AppDataDirectory` and `FileSystem.Current.CacheDirectory`.
- **`MComic.Infrastructure`** provides `IStorageDirectoryResolver` (`StorageDirectoryResolver`) to map `IApplicationStoragePaths` to the logical directory tree, plus `DefaultApplicationStoragePaths` (registered via `TryAddSingleton`) as a fallback for non-MAUI hosts and diagnostics.

### Logical Storage Layout

```text
{AppDataDirectory}/
├── Database/
│   └── mcomic.db
├── Library/
│   ├── Comics/
│   │   ├── <sha256-comic-id>.<ext>
│   │   └── <sha256-comic-id>.meta.json
│   └── Covers/
└── Temporary/
    └── <sha256-comic-id>.<op-id>.download.tmp

{CacheDirectory}/
├── Pages/
└── Thumbnails/
```

Placing `Temporary/` under `{AppDataDirectory}` ensures that atomic `File.Move` promotion into `Library/Comics/` stays on the same filesystem mount across Android, iOS, macOS, and Windows, while disposable `Pages/` and `Thumbnails/` cache directories reside under platform-managed `{CacheDirectory}`.

---

## 5. Local Comic Storage, Atomic Downloads, and Recovery

`ILocalComicStorage` is implemented by `LocalComicStorage`:

- **Deterministic, traversal-proof file naming:** Each `ComicId` is mapped to a lowercase SHA-256 hex digest (`64` hex characters) paired with a canonical format extension (`.cbz`, `.cbr`, `.cb7`, `.cbt`, `.pdf`, `.mcomic`), eliminating path traversal, OS reserved-name issues, and case-sensitivity collisions. Defense-in-depth `EnsureWithinDirectory` checks verify all resolved paths remain within their target directory.
- **Streaming I/O:** Content is copied asynchronously in configurable chunks (default 80 KiB) without buffering entire comics in memory.
- **Atomic persistence:**
  1. Write stream to `Temporary/{key}.{opId}.download.tmp`.
  2. Flush and close the stream.
  3. Validate the file exists on disk and matches expected `FileSizeBytes` when provided.
  4. Write the metadata manifest to `Temporary/{key}.{opId}.meta.tmp`.
  5. Atomically move the content file into `Library/Comics/{key}.{ext}` and the manifest into `Library/Comics/{key}.meta.json`.
- **Duplicate concurrent download prevention:** `ComicDownloadService` acquires a per-comic asynchronous lease from the singleton `IDownloadExecutionCoordinator` (`DownloadExecutionCoordinator`). Concurrent callers for the same `ComicId` serialize cleanly; once the first download finishes, subsequent non-overwrite callers reuse the completed local file (`AlreadyDownloaded = true`) without calling the remote provider again.
- **Interrupted download recovery:**
  - Failures or cancellations during streaming delete the staged temporary files immediately; previously completed local comics remain untouched during failed overwrites.
  - Incomplete files live only in `Temporary/` and are never exposed by `ExistsAsync`, `GetLocalContentAsync`, or `GetAllLocalContentAsync`.
  - Abandoned temporary files left by an abrupt process crash are cleaned up automatically for the target comic on its next download attempt, and globally via `ICacheManagementService.CleanupOrphanedTemporaryFilesAsync`.

---

## 6. Cache Management and Active-Resource Safety

`ICacheManagementService` is implemented by `FileSystemCacheManagementService`:

- Operates strictly on `{CacheDirectory}/Pages`, `{CacheDirectory}/Thumbnails`, and `{AppDataDirectory}/Temporary`.
- Never enumerates or deletes permanent files in `Library/Comics`, `Library/Covers`, or `Database/mcomic.db`.
- Supports entry enumeration (`GetCacheEntriesAsync`), usage calculation (`GetCacheSizeBytesAsync`), deterministic age-based expiration (`RemoveExpiredEntriesAsync`), oldest-first size-limit eviction (`EnforceSizeLimitAsync`), orphaned temporary-file cleanup (`CleanupOrphanedTemporaryFilesAsync`), and full cache clearing (`ClearCacheAsync`).
- Coordinates with `IActiveStorageResourceTracker` (`ActiveStorageResourceTracker`), which tracks active download temp files and open local comic read streams (and will track active reader page cache files in Stage 4). Active files are skipped and reported in `CacheCleanupResult.SkippedActiveFiles`.

---

## 7. Dependency Injection Configuration

- **MAUI Composition Root (`src/MComic/MauiProgram.cs`):**
  1. Registers `MauiApplicationStoragePaths` as `IApplicationStoragePaths` (singleton).
  2. Calls `builder.Services.AddMComicApplication()`.
  3. Calls `builder.Services.AddMComicInfrastructure()`.
- **Infrastructure (`InfrastructureServiceCollectionExtensions`):**
  - `ISqliteConnectionFactory` opens a fresh `SqliteConnection` per operation (no shared non-thread-safe connection instances).
  - `IComicLibraryRepository` and `IReadingProgressRepository` are registered as `Transient` to align with transient Application services in MAUI.
  - `ISqliteDatabaseInitializer`, `IStorageDirectoryResolver`, `IActiveStorageResourceTracker`, `ILocalComicStorage`, and `ICacheManagementService` are registered as `Singleton`.
  - Existing Google Drive provider registrations (`AddMComicGoogleDriveProvider`) are preserved intact.

---

## 8. Known Limitations

- **No HTTP Range / byte-level download resumption:** Current `IComicStorageProvider` contracts expose forward-only streaming (`OpenReadAsync`) without range-request semantics. Interrupted downloads are recovered safely by cleaning up incomplete temporary files and restarting cleanly from byte 0.
- **Reader cache integration boundary:** `Cache/Pages/` and `Cache/Thumbnails/` storage directories, cleanup policies, and `IActiveStorageResourceTracker` are ready for Stage 4 (`MComic.Reader`), which will populate and lease rendered page/thumbnail cache files.
- **ImageFolder offline packaging:** `LocalComicStorage` supports persisting single-stream `ComicFormat.ImageFolder` payloads under `.mcomic`; multi-file folder extraction/rendering belongs to Stage 4.
