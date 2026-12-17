# Google Drive Public Content Provider (Stage 02)

## 1. Architecture Overview

The Google Drive public content provider is implemented exclusively in `MComic.Infrastructure` under `MComic.Infrastructure.Providers.GoogleDrive`. It consumes the provider-independent contracts defined in Stage 01 (`MComic.Application` and `MComic.Domain`) without introducing any Google-specific dependencies, DTOs, or SDK references into the Domain or Application layers.

### Implemented Application Contracts

- **`IComicProvider`** (`GoogleDriveComicProvider`): handles public folder collection discovery, recursive comic discovery, direct file discovery, and metadata retrieval under provider identifier `google-drive`.
- **`IComicStorageProvider`** (`GoogleDriveStorageProvider`): handles streaming file reads (`OpenReadAsync`) and chunked downloads with progress reporting (`DownloadAsync`) under provider identifier `google-drive`.

### Internal Infrastructure Components

Every Infrastructure service is declared behind its own interface and registered in DI via `InfrastructureServiceCollectionExtensions`:

| Interface | Implementation | Responsibility |
|---|---|---|
| `IGoogleDriveUrlParser` | `GoogleDriveUrlParser` | Parses and validates public Google Drive URLs, raw Drive IDs, and `ProviderContentReference` instances. |
| `IGoogleDriveApiClient` | `GoogleDriveApiClient` | Executes Google Drive API v3 REST calls over `IHttpClientFactory` (`System.Text.Json`), handles pagination and streaming downloads, and translates API errors. |
| `IGoogleDriveRetryPolicy` | `GoogleDriveRetryPolicy` | Applies bounded exponential backoff with jitter and `Retry-After` support for transient HTTP and network failures. |
| `IGoogleDriveDelayProvider` | `SystemGoogleDriveDelayProvider` | Wraps asynchronous retry delays for deterministic testing. |
| `IGoogleDriveJitterProvider` | `RandomGoogleDriveJitterProvider` | Supplies `[0.0, 1.0)` jitter multipliers for retry backoff. |
| `IGoogleDriveContentClassifier` | `GoogleDriveContentClassifier` | Identifies folders, shortcuts, Google Workspace native files, supported comic formats, standalone page images, and potential cover images. |
| `IGoogleDriveModelMapper` | `GoogleDriveModelMapper` | Extracts normalized metadata, sanitizes untrusted remote file names, applies natural name ordering, and maps Google Drive DTOs to Domain entities and value objects. |

### Dependency Injection

Register the provider alongside the Application layer:

```csharp
services.AddMComicApplication();
services.AddMComicInfrastructure(options =>
{
    options.ApiKey = configuration["GoogleDrive:ApiKey"];
    options.DefaultRootFolderId = configuration["GoogleDrive:DefaultRootFolderId"];
});
```

`AddMComicGoogleDriveProvider` uses `TryAddEnumerable` for `IComicProvider` and `IComicStorageProvider` so additional cloud providers (such as Dropbox or OneDrive) can be registered alongside Google Drive in future stages without duplicating registrations.

---

## 2. Supported Public URL Formats

`GoogleDriveUrlParser` accepts only `http` or `https` URLs hosted on `drive.google.com` or `drive.usercontent.google.com`, as well as validated raw Google Drive identifiers (`[A-Za-z0-9_-]{3,128}`):

| Category | Supported Formats |
|---|---|
| Public folder URLs | `https://drive.google.com/drive/folders/{id}`<br>`https://drive.google.com/drive/u/{n}/folders/{id}`<br>`https://drive.google.com/drive/mobile/folders/{id}`<br>`https://drive.google.com/folderview?id={id}` |
| Direct file URLs | `https://drive.google.com/file/d/{id}/view`<br>`https://drive.google.com/file/d/{id}/edit`<br>`https://drive.google.com/file/d/{id}/preview`<br>`https://drive.google.com/file/u/{n}/d/{id}/view` |
| Direct download / generic URLs | `https://drive.google.com/uc?id={id}&export=download`<br>`https://drive.usercontent.google.com/download?id={id}&export=download`<br>`https://drive.google.com/open?id={id}` |

- Additional query and tracking parameters (`usp=sharing`, `utm_*`, `hl`, `pli`, `authuser`, etc.) are safely ignored.
- Optional `resourcekey` query parameters are extracted and forwarded via the Google Drive `X-Goog-Drive-Resource-Keys` request header when present.
- Invalid hosts, unsupported schemes, missing identifiers, and unsafe path traversal characters are rejected with `ValidationException`.

---

## 3. Supported Content Formats

### Single-File Comics

Identified primarily by file extension (`ComicFormatResolver.FromFileExtension`) and secondarily by unambiguous MIME types:

- **CBZ** (`.cbz`, `application/vnd.comicbook+zip`, `application/x-cbz`)
- **CBR** (`.cbr`, `application/vnd.comicbook-rar`, `application/x-cbr`)
- **CB7** (`.cb7`, `application/x-cb7`)
- **CBT** (`.cbt`, `application/x-cbt`)
- **PDF** (`.pdf`, `application/pdf`)

Generic archives (`.zip`, `.rar`) and unrelated files (`.txt`, `.docx`, Google Workspace native documents) are not assumed to be comics and are excluded during discovery.

### Standalone Image Folders

Folders containing supported image files (`.jpg`, `.jpeg`, `.png`, `.webp`, `.gif`, `.bmp` or their corresponding `image/*` MIME types) and no comic archive/PDF files are mapped as `ComicFormat.ImageFolder` comics with deterministically ordered `ComicPage` entries (natural numeric ordering such as `page2.png` before `page10.png`).

### Cover Image Identification

- For single-file comics, sibling images in the same folder are matched in priority order:
  1. Exact file stem match (e.g., `Issue 01.cbz` -> `Issue 01.jpg`).
  2. Explicit cover suffix match (e.g., `Issue 01.cover.png`, `Issue 01_cover.jpg`, `Issue 01-cover.webp`).
  3. Folder-level cover image (`cover.*`, `folder.*`, `poster.*`, `thumbnail.*`, `thumb.*`, `front.*`) when the folder contains a single comic file.
- For `ImageFolder` comics, an explicit cover image (`cover.*`, `folder.*`, etc.) is selected when present; otherwise, the first ordered page image is used.

---

## 4. Configuration and Security Requirements

### API Configuration

Unauthenticated public access to Google Drive API v3 requires a Google Cloud API key with the **Google Drive API** enabled. Configure it externally via `GoogleDriveProviderOptions`:

- `ApiKey` (`string?`): Google API key supplied at runtime via user secrets, environment variables, or platform configuration. **Never commit API keys to source control.**
- `BaseUrl` (`string`, default `https://www.googleapis.com/drive/v3/`): Drive API v3 base URL.
- `DefaultRootFolderId` (`string?`, optional): Default public root folder ID or URL used when `DiscoverCollectionsAsync(null, ...)` is called.
- `PageSize` (`int`, default `100`, range `1..1000`): Page size per folder listing request.
- `MaxDiscoveryDepth` (`int`, default `5`, range `1..20`): Maximum subfolder recursion depth.
- `MaxRetryAttempts` (`int`, default `3`, range `0..10`): Maximum retries for transient failures.
- `InitialRetryDelay` (`TimeSpan`, default `250ms`): Initial exponential backoff delay.
- `MaxRetryDelay` (`TimeSpan`, default `10s`): Upper bound for backoff and `Retry-After` delays.
- `RequestTimeout` (`TimeSpan`, default `30s`): Per-request HTTP timeout.
- `DownloadBufferSize` (`int`, default `81920`, range `1024..4194304`): Streaming buffer size in bytes.

### Security Measures

- No OAuth flow, private account integration, or service-account credentials are used.
- API keys are never logged and are redacted if echoed in upstream error messages.
- Remote file and folder names are treated as untrusted and sanitized against path traversal (`..`, `/`, `\`) before constructing Domain value objects.
- Access restrictions are never bypassed; private or non-downloadable resources fail with `ProviderAccessException`.

---

## 5. Discovery, Pagination, and File Retrieval

### Discovery and Pagination

- Folder discovery uses `GET /files/{id}` for metadata and `GET /files?q='{id}' in parents and trashed = false` for child enumeration without downloading file contents.
- Pagination follows `nextPageToken` until exhausted, guards against repeated/cyclic tokens, deduplicates items by Google Drive `id`, and excludes trashed items.
- Nested folders are traversed up to `MaxDiscoveryDepth` with a visited-folder set preventing cycles and duplicate entries.
- Discovered collections, comics, and image pages are sorted deterministically using natural name ordering with resource ID tie-breakers.

### File Retrieval and Stage 03 Boundary

- `OpenReadAsync` calls `GET /files/{id}?alt=media&supportsAllDrives=true` with `HttpCompletionOption.ResponseHeadersRead` and returns an `HttpResponseStream` wrapper that disposes both the content stream and the underlying `HttpResponseMessage` when closed.
- `DownloadAsync` streams chunks directly into the caller's destination stream using `ArrayPool<byte>` buffers without loading complete comic files into memory, emitting `DownloadProgress` updates when bytes are read.
- Local SQLite persistence, offline library indexing, and resumable local file storage are intentionally deferred to **Stage 03** (`IComicLibraryRepository` and `ILocalComicStorage`).

---

## 6. Error Handling and Retry Strategy

| Condition | Retry Behavior | Resulting Exception |
|---|---|---|
| Caller `CancellationToken` canceled | Never retried | `OperationCanceledException` (propagated directly) |
| HTTP `429 Too Many Requests` | Retried up to `MaxRetryAttempts` (honors `Retry-After`, capped by `MaxRetryDelay`) | `ProviderAccessException` when exhausted |
| HTTP `403` with `rateLimitExceeded`, `userRateLimitExceeded`, `sharingRateLimitExceeded`, `backendError` | Retried up to `MaxRetryAttempts` | `ProviderAccessException` when exhausted |
| HTTP `408`, `500`, `502`, `503`, `504` | Retried with exponential backoff + jitter | `ProviderAccessException` when exhausted |
| Transient `HttpRequestException`, `IOException`, or internal HTTP timeout | Retried up to `MaxRetryAttempts` | `ProviderAccessException` when exhausted |
| HTTP `404 Not Found` or trashed resource | Not retried | `NotFoundException` |
| HTTP `400 Bad Request` or invalid URL/ID | Not retried | `ValidationException` |
| HTTP `401 Unauthorized` or non-rate-limit `403` (`forbidden`, `insufficientFilePermissions`, `cannotDownloadFile`) | Not retried | `ProviderAccessException` |
| Unsupported single-file comic format | Not retried | `UnsupportedComicFormatException` |

---

## 7. Known Limitations

- **Public resources only:** Private Google Drive folders/files and Google OAuth authentication are out of scope.
- **Google Drive shortcuts:** Items with MIME type `application/vnd.google-apps.shortcut` are ignored during folder enumeration and rejected with `ProviderAccessException` when targeted directly.
- **Google Workspace native documents:** Docs, Sheets, Slides, and other `application/vnd.google-apps.*` files are not binary comic files and are excluded.
- **API key required:** Google Drive API v3 requires a configured API key even for publicly shared links; missing keys fail fast with `ProviderAccessException`.
- **No archive extraction or rendering:** Stage 02 identifies formats and streams bytes only; CBZ/CBR/PDF parsing and page rendering belong to Stage 04.

---

## 8. Running Provider Tests

All Stage 02 tests are deterministic and use mocked HTTP responses (no real Google Drive account or network access required):

```powershell
dotnet test --project tests/MComic.Infrastructure.Tests/MComic.Infrastructure.Tests.csproj
```
