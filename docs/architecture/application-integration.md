# Application Integration, Reliability and Lifecycle (Stage 06)

## 1. End-to-End Integration Map

MComic integrates all layers through provider-independent contracts in `MComic.Domain` and `MComic.Application` with zero cross-layer leakage:

```text
DiscoverPage / DiscoverViewModel
        │
        ▼
IComicDiscoveryService (ComicDiscoveryService)
        ├──▶ IComicProviderRegistry ──▶ GoogleDriveComicProvider ──▶ GoogleDriveApiClient ──▶ GoogleDriveRetryPolicy ──▶ Google Drive API v3
        └──▶ IComicLibraryRepository (SqliteComicLibraryRepository) ──▶ SQLite (mcomic.db)
                │  (persists new collections/comics; merges refreshed metadata while preserving
                │   IsFavorite, ReadingProgress, CreatedAt, and previously inspected Pages)
                ▼
HomeViewModel / LibraryViewModel / ComicDetailsViewModel
        ├──▶ IComicCatalogService (ComicCatalogService) ──▶ SQLite + ILocalComicStorage (offline availability)
        ├──▶ IFavoriteService (FavoriteService) ──▶ SQLite
        ├──▶ IComicCoverService (ComicCoverService) ──▶ IComicStorageProvider (bounded 50-item in-memory cache, 5 MiB limit)
        └──▶ IDownloadTrackerService (DownloadTrackerService)
                │
                ▼
        IComicDownloadService (ComicDownloadService)
                ├──▶ IDownloadExecutionCoordinator (DownloadExecutionCoordinator)
                │      (per-comic serialization + bounded global concurrency = 3)
                ├──▶ IComicStorageProvider (GoogleDriveStorageProvider)
                └──▶ ILocalComicStorage (LocalComicStorage)
                       ├── Temporary/{sha256}.{opId}.download.tmp  (active-lease tracked)
                       └── Atomic File.Move ──▶ Library/Comics/{sha256}.{ext} + .meta.json
                                │
                                ▼
ReaderPage / ReaderViewModel ──▶ IComicReaderService (ComicReaderService)
        ├──▶ IComicContentSourceFactory (ComicContentSourceFactory)
        │      ├── Local offline comic (ILocalComicStorage, offline-first)
        │      ├── Remote CBZ (validated reusable cache under Cache/Pages/{sha256}.archive.cbz)
        │      ├── Local image folder (LocalDirectoryImageFolderSource)
        │      └── Provider image folder (ProviderImageFolderSource)
        ├──▶ IComicReaderSession (ComicReaderSession, caller-owned IAsyncDisposable)
        │      ├── IReaderPageCache (Cache/Pages/, active-lease protected)
        │      ├── IImageMetadataInspector (binary PNG/JPEG/WebP header validation)
        │      └── IReadingProgressService (debounced writes + immediate flush on completion/close/suspend)
        └──▶ IStorageResourceLeaseTracker / ActiveStorageResourceTracker ◀── ICacheManagementService
```

---

## 2. Component Ownership and Service Lifetimes

| Layer | Singleton Services | Transient Services | Caller-Owned Resources |
|---|---|---|---|
| **Application** | `IDateTimeProvider`, `IComicProviderRegistry`, `IDownloadExecutionCoordinator` | `IComicDiscoveryService`, `IComicCatalogService`, `IFavoriteService`, `IReadingProgressService`, `ILocalLibraryService`, `IComicDownloadService` | Download leases (`IDisposable`) |
| **Infrastructure** | `IApplicationStoragePaths`, `IStorageDirectoryResolver`, `IActiveStorageResourceTracker`, `IStorageResourceLeaseTracker`, `ISqliteConnectionFactory`, `ISqliteDatabaseInitializer`, `ILocalComicStorage`, `ICacheManagementService`, Google Drive services (`IGoogleDrive*`, `IComicProvider`, `IComicStorageProvider`) | `IComicLibraryRepository`, `IReadingProgressRepository` | Per-operation `SqliteConnection`, `TrackedReadStream`, `HttpResponseStream` |
| **Reader** | `INaturalPageOrderComparer`, `IImageMetadataInspector`, `IReaderPageCache`, `IComicContentSourceFactory` | `IComicReaderService`, `IReaderContentProvider` | `IComicReaderSession`, `IComicContentSource`, `ReaderPageContent` |
| **Presentation** | `ILocalizationService`, `IPreferencesStore`, `IThemeService`, `IAppSettingsService`, `INavigationService`, `IDialogService`, `IUiDispatcher`, `IDownloadTrackerService`, `IComicCoverService`, `IProviderConfigurationStatusService`, `AppShell` | All 7 ViewModels and 7 Pages | Page-scoped `_appearingCts` (`CancellationTokenSource`) |

---

## 3. Reliability, Failure Propagation, and Cancellation

### Failure Propagation

- **Infrastructure (`GoogleDriveApiClient`, `GoogleDriveRetryPolicy`):** Retries only transient failures (`HTTP 429`, `408`, `5xx`, transient `403` rate-limit reasons, `HttpRequestException`, `IOException`, internal `HttpClient` timeouts) with bounded exponential backoff, jitter, and `Retry-After` capping. Permanent errors (`400`, `401`, non-rate-limit `403`, `404`) are never retried and translate to `ValidationException`, `ProviderAccessException`, or `NotFoundException`.
- **Application & Persistence:** SQLite and filesystem errors translate to `PersistenceException` with English technical context; caller `OperationCanceledException` is propagated untouched.
- **Presentation (`ViewModelBase`, `DownloadTrackerService`):** Maps Application exceptions to localized (`pt-BR` / `en-US`) user-facing messages (`Common_ErrorValidation`, `Common_ErrorNotFound`, `Common_ErrorProviderAccess`, `Common_ErrorUnexpected`). Cancellation is never surfaced as an application failure.

### Cancellation and Lifecycle Behavior

- **Page lifecycle:** `HomePage`, `LibraryPage`, `ComicDetailsPage`, `DownloadsPage`, `ReaderPage`, and `SettingsPage` maintain a page-scoped `CancellationTokenSource` created in `OnAppearing()` and cancelled/disposed in `OnDisappearing()`, ensuring in-flight loads and remote CBZ opens cancel immediately when navigating away.
- **Event subscription lifecycle:** `ComicDetailsViewModel` and `DownloadsViewModel` expose `Unsubscribe()` (invoked in `OnDisappearing()`) to detach `IDownloadTrackerService.StateChanged` and `DownloadEntryItem.PropertyChanged` handlers without permanently marking the ViewModel disposed, preventing handler leaks across repeated Shell tab switches and detail-to-reader navigation cycles.
- **Application lifecycle (`App.xaml.cs`):**
  - `Window.Created`: runs `ICacheManagementService.CleanupOrphanedTemporaryFilesAsync` once in the background to remove abandoned `.tmp` files left by abrupt process termination.
  - `Window.Deactivated` / `Window.Stopped`: flushes reading progress when `Shell.Current?.CurrentPage is ReaderPage`.
  - `Window.Destroying`: detaches all window event handlers.

---

## 4. Download Concurrency and Recovery

- **Bounded concurrency:** `DownloadExecutionCoordinator` enforces both per-comic serialization (preventing duplicate concurrent downloads of the same `ComicId`) and a bounded global concurrency limit (`DefaultMaxConcurrentDownloads = 3`). Waiting callers release all references cleanly on cancellation.
- **Race-free tracking:** `DownloadTrackerService.StartDownloadAsync` registers the `ActiveDownloadContext` in `_active` before invoking `ExecuteDownloadCoreAsync`, preventing premature removal races on fast/synchronous completions.
- **Atomic promotion and recovery:** `LocalComicStorage` streams chunks into `Temporary/{sha256}.{opId}.download.tmp`, validates byte counts against `FileSizeBytes` when declared, and promotes atomically via `File.Move` into `Library/Comics/`. Interrupted or cancelled downloads delete temporary files immediately and never expose partial files as offline content.

---

## 5. Reader Lifecycle and Resource Disposal

- **Idempotent disposal:** `ReaderViewModel.DisposeAsync()` is idempotent (`Interlocked.Exchange(ref _disposed, 1)`), preventing `ObjectDisposedException` on `_sessionGate` when disposed both explicitly and during DI container teardown.
- **Remote CBZ cache reuse:** `ComicContentSourceFactory.OpenRemoteCbzAsync` reuses validated `{CacheDirectory}/Pages/{sha256}.archive.cbz` files under an active lease when `UseDiskPageCache` is enabled, avoiding redundant network downloads on reopen and recovering automatically if the cached file is corrupted.
- **Lease safety:** Every open archive, page cache file, and temporary staging file is tracked in `IStorageResourceLeaseTracker` so `FileSystemCacheManagementService` skips active files during cache cleanup.

---

## 6. Security Boundaries Reviewed

- **API key protection:** `GoogleDriveApiClient.SanitizeErrorMessage` redacts both `key=...` query strings and any verbatim occurrence of the configured `GoogleDriveProviderOptions.ApiKey`. API keys are never logged or surfaced in UI messages.
- **Archive and path safety:** `CbzArchiveContentSource` rejects null bytes, rooted paths, drive prefixes, and `.`/`..` traversal segments, and enforces `MaxArchiveEntries` (`5,000`), `MaxEntryUncompressedSizeBytes` (`50 MiB`), and `MaxTotalUncompressedSizeBytes` (`2 GiB`). `LocalComicStorage` hashes comic IDs with SHA-256 and validates all resolved paths with `EnsureWithinDirectory`.
- **Binary image validation:** `ImageMetadataInspector` validates PNG, JPEG, and WebP binary headers instead of trusting file extensions alone.
