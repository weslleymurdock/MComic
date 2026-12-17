# Comic Reader Engine (Stage 04)

## 1. Architecture Overview

The comic reader engine lives in the dedicated **`MComic.Reader`** project (`src/MComic.Reader/MComic.Reader.csproj`), targeting `net11.0` with **zero** dependencies on .NET MAUI, UraniumUI, SQLite, or any external content provider (such as Google Drive).

### Project Dependency Boundaries

```text
MComic (MAUI App)
 ├── MComic.Domain
 ├── MComic.Application
 ├── MComic.Infrastructure  ──▶ MComic.Application, MComic.Domain
 └── MComic.Reader          ──▶ MComic.Application, MComic.Domain
```

- `MComic.Reader` depends only on `MComic.Domain` and `MComic.Application`.
- Shared active-file lease tracking between `MComic.Reader` and `MComic.Infrastructure`'s `FileSystemCacheManagementService` is bridged through `IStorageResourceLeaseTracker` in `MComic.Application.Abstractions.Storage`, which `IActiveStorageResourceTracker` inherits for 100% backward compatibility with Stage 3.
- `MComic.Reader` requires **zero additional NuGet packages** beyond the .NET 11 shared framework (`System.IO.Compression`, `Microsoft.Extensions.*`).

### Core Services and Contracts

| Interface | Implementation | Lifetime | Responsibility |
|---|---|---|---|
| `IComicReaderService` | `ComicReaderService` | Transient | Opens library comics, local CBZ files, and local image folders; restores progress and creates `IComicReaderSession` instances. |
| `IComicReaderSession` | `ComicReaderSession` | Caller-owned (`IAsyncDisposable`) | Coordinates page loading, navigation, reading direction/mode, bounded prefetching, progress persistence, and deterministic disposal. |
| `IReaderContentProvider` | `ReaderContentProvider` | Transient | Implements the existing Application-layer reader content abstraction. |
| `IComicContentSourceFactory` | `ComicContentSourceFactory` | Singleton | Resolves offline local storage, remote CBZ caching, local directories, provider-backed image folders, and downloaded `.mcomic` packages. |
| `INaturalPageOrderComparer` | `NaturalPageOrderComparer` | Singleton | Culture-invariant, deterministic natural sorting for page names and nested archive paths. |
| `IImageMetadataInspector` | `ImageMetadataInspector` | Singleton | Zero-dependency binary header validation and dimension extraction for JPEG, PNG, and WebP. |
| `IReaderPageCache` | `ReaderPageCache` | Singleton | Atomic staging and active-lease-protected reading of disposable page files under `{CacheDirectory}/Pages/`. |
| `IReaderNavigator` | `ReaderNavigator` | Per-session | UI-independent page navigation state machine. |

---

## 2. CBZ Inspection Strategy and Archive Safety

`CbzArchiveContentSource` uses `System.IO.Compression.ZipArchive` (`ZipArchiveMode.Read`) over a seekable backing stream without extracting the entire archive.

### Inspection Rules

1. **Entry path safety:** Every entry's `FullName` is validated before inspection. Null bytes (`\0`), absolute/rooted paths (`/`, `\`), Windows drive-letter prefixes (`C:`), and path traversal segments (`.`, `..`) immediately raise `CorruptArchiveException`.
2. **Filtered entries:** Directory entries, operating-system metadata (`__MACOSX/`, `.DS_Store`, `Thumbs.db`, `desktop.ini`, AppleDouble `._*`), and non-image metadata files (`ComicInfo.xml`, `.txt`, `.json`, etc.) are ignored.
3. **Supported image identification:** Only supported image extensions (`.jpg`, `.jpeg`, `.png`, `.webp`, case-insensitive) are indexed as candidate pages; actual binary headers are validated via `IImageMetadataInspector` before exposing any page stream.
4. **Cover selection:** Prefers an entry whose stem matches `cover` or `folder` (case-insensitive); otherwise selects the first naturally ordered page.
5. **Configurable safety defaults (`ReaderOptions`):**
   - `MaxArchiveEntries`: `5,000` entries (accommodates large omnibuses while blocking entry-flood attacks).
   - `MaxEntryUncompressedSizeBytes`: `50 MiB` per single page image (supports high-resolution double-page spreads while blocking decompression bombs).
   - `MaxTotalUncompressedSizeBytes`: `2 GiB` cumulative uncompressed image payload per archive.
6. **Thread-safe access:** `ZipArchive` is not thread-safe; `CbzArchiveContentSource` serializes archive entry reads with a per-source `SemaphoreSlim`, staging each requested page into `IReaderPageCache` and releasing the lock immediately so concurrent page requests never corrupt archive state.

---

## 3. Deterministic Natural Page Ordering

`NaturalPageOrderComparer` provides a total, antisymmetric, culture-invariant order:

1. Path separators (`/` and `\`) are normalized and paths are compared segment by segment so nested chapter directories sort naturally (`chapter1/2.jpg` before `chapter1/10.jpg`, `chapter2/1.jpg` before `chapter10/1.jpg`).
2. Leaf file names compare their base stems naturally before comparing extensions, so mixed extensions (`1.jpg`, `2.png`, `10.webp`) sort by page number.
3. Digit runs are compared numerically without integer overflow using leading-zero-trimmed spans.
4. Equal numeric values tie-break deterministically by raw digit token length (`1.jpg` before `01.jpg`).
5. Non-digit characters compare case-insensitively with `CultureInfo.InvariantCulture`, with ordinal comparison on raw strings as the final tie-breaker.

---

## 4. Image Folder Support

The reader supports three `ComicFormat.ImageFolder` scenarios without assuming every folder is a physical directory:

1. **Local image folders (`LocalDirectoryImageFolderSource`):** Enumerates supported images recursively inside a local directory, validates paths stay within the root directory, ignores OS metadata and non-image files, orders naturally, and opens files on demand with `FileShare.Read` and `IStorageResourceLeaseTracker` protection.
2. **Provider-backed image folders (`ProviderImageFolderSource`):** Reads `ComicBook.Pages` entries carrying `ProviderContentReference` values on demand via `IComicProviderRegistry.GetStorageProvider(...)`, staging each fetched page in `IReaderPageCache`.
3. **Downloaded `.mcomic` packages:** Stage 3 `ILocalComicStorage` persists downloaded `ComicFormat.ImageFolder` payloads under `Library/Comics/<sha256>.mcomic`. `ComicContentSourceFactory` checks `ILocalComicStorage` first (offline-first), validates the ZIP signature of `.mcomic` packages, and opens them through `CbzArchiveContentSource` with `ComicFormat.ImageFolder` without requiring network access.

---

## 5. Image Metadata and Validation

`ImageMetadataInspector` validates binary headers and extracts `Width`, `Height`, `ComicImageFormat`, and `SizeBytes` without decoding full pixel buffers:

- **PNG:** Validates 8-byte signature + `IHDR` chunk (length `13`), reads big-endian width and height.
- **JPEG:** Validates `FF D8` SOI marker and walks marker segments (bounded to `4,096` markers) until a Start-Of-Frame (`SOF0`–`SOF15`, excluding DHT/JPG/DAC) segment provides big-endian height and width.
- **WebP:** Validates `RIFF....WEBP` header and parses `VP8 ` (lossy), `VP8L` (lossless), or `VP8X` (extended) dimension headers.
- File extensions are never trusted alone; empty streams, truncated headers, zero/excessive dimensions (`> 65,535`), and unsupported binary formats (e.g., GIF, BMP, plain text) throw `InvalidComicImageException`.

---

## 6. Page Loading, Memory Management, and Cache Integration

- **On-demand loading:** Pages are never preloaded en masse and decoded bitmaps are never retained in memory.
- **Disposable disk page cache (`ReaderPageCache`):** Pages extracted from CBZ archives or fetched from remote providers are staged atomically (`.tmp` → `File.Move`) under `{CacheDirectory}/Pages/<sha256(comicId)>/<sha256(pageKey)>.page`.
- **Active lease protection:** Every temporary write and every returned `ReaderPageContent` stream holds an active lease in `IStorageResourceLeaseTracker` (backed by Stage 3's singleton `ActiveStorageResourceTracker`). `FileSystemCacheManagementService` checks `IsActive` before deleting any cache entry and skips active reader pages (`SkippedActiveFiles`), while permanent `Library/Comics/` files remain untouched.
- **Bounded prefetching:** Configurable via `ReaderOptions.PrefetchAheadCount` (clamped `0..3`, default `1`). Prefetches only into the disposable disk cache, cancels previous prefetch windows on rapid navigation, and cancels/awaits cleanly on session close.

---

## 7. Navigation and Reading Direction

`ReaderNavigator` exposes UI-independent navigation using **zero-based page indexing** (`0 .. PageCount - 1`):

- **Supported operations:** `MoveFirst`, `MoveLast`, `MoveNext`, `MovePrevious`, `MoveToPage(int)`.
- **Boundary semantics:** Non-wrapping. `MovePrevious` at index `0` and `MoveNext` at `PageCount - 1` return `false` without changing page.
- **Out-of-range requests:** `MoveToPage` throws `ArgumentOutOfRangeException` for negative indexes, indexes `>= PageCount`, or any index on an empty comic.
- **Empty comics (`PageCount == 0`):** `HasPages = false`, `CurrentPageIndex = 0`, all relative move operations return `false`.
- **Reading direction & mode:** Supports `LeftToRight`, `RightToLeft`, and `Vertical` directions alongside `SinglePage`, `Horizontal`, and `Vertical` reading modes. Changing direction or mode preserves `CurrentPageIndex`.

---

## 8. Reading Progress Integration

`ComicReaderService` and `ComicReaderSession` reuse `IReadingProgressService` and `IComicLibraryRepository` without any direct SQLite access:

- **Restoration:** When opening a library comic, prior `ReadingProgressDto` is restored. If the comic's actual page count changed since the last session, the persisted page index is clamped to `[0, PageCount - 1]` and `ComicBook.SetPages(...)` is synchronized so `IReadingProgressService` validates against the real page count.
- **Throttled persistence:** During rapid navigation, non-terminal page writes are debounced by `ReaderOptions.ProgressPersistenceMinInterval` (default `2s`). Completion transitions (reaching the last page), reading direction changes, explicit `SaveProgressAsync` calls, and session `CloseAsync`/`DisposeAsync` always flush dirty progress immediately.

---

## 9. Session Lifecycle and Resource Ownership

- **Session ownership:** Opening a session via `IComicReaderService` transfers ownership of the `IComicReaderSession` (and its underlying `IComicContentSource`) to the caller.
- **Page stream ownership:** `LoadPageAsync` / `LoadCurrentPageAsync` return `ReaderPageContent` (`IAsyncDisposable`, `IDisposable`). Callers must dispose each `ReaderPageContent` to close the stream and release its `IStorageResourceLeaseTracker` lease.
- **Idempotent close/dispose:** `CloseAsync` and `DisposeAsync` are idempotent, cancel and await background prefetching, flush dirty progress, and dispose archive/file streams so Windows file locks are released immediately.
- **Closed-session safety:** Any operation invoked after close throws `ReaderSessionClosedException`.
- **Failure & cancellation safety:** Cancellation or errors during session opening or page inspection immediately dispose opened streams and release leases without leaking file handles. Multiple independent sessions on the same archive do not interfere on disposal.

---

## 10. Supported Formats and Known Limitations

- **Supported in Stage 4:** CBZ (`.cbz`), local image folders, provider-backed `ImageFolder` comics, downloaded `.mcomic` ZIP packages, JPEG, PNG, and WebP.
- **Explicitly out of scope (future stages):** CBR/RAR, CB7, CBT, PDF rendering, MAUI/UraniumUI reader UI, gestures, zoom, and viewport animations (Stage 5).
