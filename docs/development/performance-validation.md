# Performance and Platform Validation (Stage 06)

## 1. Reproducible Performance and Memory Baseline

Measurements were captured using `MComic.Reader.Tests.Sessions.PerformanceObservationTests.CaptureReproduciblePerformanceAndMemoryBaseline` on Windows (`net11.0`, x64, .NET `11.0.1`) against real SQLite storage, real local filesystem I/O, and a generated **23.45 MiB CBZ archive (150 pages × 160 KiB PNG-headed payloads)**.

### Measured Results

| Scenario | Measured Value | Observation |
|---|---|---|
| SQLite `GetAllComicsAsync` (50 comics) | `12.93 ms` | Fast full-library hydration using batched queries (`comics`, `comic_pages`, `reading_progress`). |
| `LocalComicStorage.SaveContentAsync` (~23.45 MiB streaming write) | `62.32 ms` (`376.3 MiB/s`) | Chunked async streaming (`80 KiB` buffer) + atomic `File.Move`; no full-file buffering. |
| Large CBZ open (`OpenLocalCbzAsync`, 150 pages) | `7.82 ms` | Central-directory inspection only; zero archive extraction on open. |
| Cold single-page load (160 KiB ZIP entry -> `Cache/Pages/` + header validation) | `19.80 ms` | Extracts and validates only the requested page on demand. |
| Cached single-page load (160 KiB from `Cache/Pages/`) | `4.25 ms` | **4.7× faster** than cold extraction; protected by active `IStorageResourceLeaseTracker` lease. |
| 25× repeated Open -> Navigate -> Load -> Close cycles | `199.28 ms` (`7.97 ms/cycle`) | Deterministic stream and archive disposal per cycle. |
| Managed heap delta across 25 cycles (after forced GC) | `1,280.5 KiB` -> `1,295.5 KiB` (`+14.9 KiB`) | Confirms the 23.45 MiB archive and 25× page buffers are not retained in managed memory; `0` skipped active leases on cache clear. |

### Optimizations Verified in Stage 06

- **Remote CBZ cache reuse (`ComicContentSourceFactory.OpenRemoteCbzAsync`):** Reopening a remote CBZ reuses the validated cached archive under `Cache/Pages/{sha256}.archive.cbz`, reducing provider `OpenReadAsync` calls from `2` to `1` across consecutive opens while recovering automatically if the cached file is corrupted.
- **Bounded global download concurrency (`DownloadExecutionCoordinator`):** Caps concurrent downloads across distinct comics to `3` by default, protecting mobile memory, bandwidth, and Google Drive API quotas.

---

## 2. Platform Build and Runtime Validation

### Compilation Validation (Executed)

| Target Framework | Command | Result |
|---|---|---|
| Full solution (`MComic.slnx`, all targets) | `dotnet build MComic.slnx --no-restore` | **Succeeded** (`0` warnings, `0` errors) |
| `net11.0-android` | `dotnet build src/MComic/MComic.csproj -f net11.0-android --no-restore` | **Succeeded** (`0` warnings, `0` errors) |
| `net11.0-windows10.0.19041.0` | `dotnet build src/MComic/MComic.csproj -f net11.0-windows10.0.19041.0 --no-restore` | **Succeeded** (`0` warnings, `0` errors) |
| `net11.0-ios` / `net11.0-maccatalyst` | Built as part of `dotnet build MComic.slnx` | **Compiled** (`0` warnings, `0` errors); signing/packaging/runtime requires a macOS host. |

### Interactive Runtime Validation (Known Limitation)

- **Headless environment limitation:** Interactive UI runtime execution and platform profiler captures (Android emulator / physical device and interactive Windows desktop UI walkthrough) were **not** executed in this automated headless environment.
- All integration, persistence, offline startup, download recovery, reader lifecycle, and managed-heap measurements were validated deterministically via `net11.0` automated integration tests.
- Manual interactive UI verification on Windows and an Android emulator remains recommended prior to Stage 8 release packaging.
