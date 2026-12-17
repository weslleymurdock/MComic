# ADR-002: CBR (RAR Archive) Support

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** Stage 07 — Additional Providers and Format Extensibility

---

## 1. Context

MComic's Stage 04 reader engine supports CBZ (`.cbz`) archives and image folders (`ComicFormat.ImageFolder`). Many comic collections distributed on public cloud folders use **CBR** (`.cbr`), which is a RAR archive (RAR4 or RAR5) containing ordered page images.

Supporting CBR requires evaluating licensing, .NET 11 / .NET MAUI cross-platform compatibility (Android, Windows, iOS, Mac Catalyst), native dependency risks, memory behavior, and archive security.

---

## 2. Technical Evaluation

### 2.1 Candidate Libraries

| Option | License | Runtime Type | RAR4 / RAR5 | MAUI Platforms | Assessment |
|---|---|---|---|---|---|
| RARLAB `unrar` / `libunrar` (native wrapper) | Proprietary UnRAR license ("may not be used to develop a RAR compatible archiver") | Native C++ binaries per ABI | Yes | Complex multi-ABI native packaging (Android, iOS, MacCatalyst, Windows) | Rejected due to restrictive license and native binary maintenance overhead. |
| **`SharpCompress` `1.0.0`** | **MIT** | **100% pure managed C#** | **Yes (RAR4 & RAR5)** | **All (`net11.0`, Android, Windows, iOS, MacCatalyst)** | **Selected.** Zero native dependencies, zero transitive NuGet dependencies on `net8.0`/`net10.0`. |

### 2.2 NuGet Verification Evidence

Queried via `https://api.nuget.org/v3-flatcontainer/sharpcompress/index.json` and `https://api.nuget.org/v3-flatcontainer/sharpcompress/1.0.0/sharpcompress.nuspec`:

- **Package:** `SharpCompress`
- **Latest Stable Version:** `1.0.0` (centrally managed in `Directory.Packages.props`)
- **License:** `MIT` (`https://licenses.nuget.org/MIT`)
- **Target Frameworks:** `net10.0`, `net8.0`, `netstandard2.0`, `net48`
- **Transitive Dependencies on `net10.0` / `net11.0`:** None (empty dependency group).
- **Maintenance:** Actively maintained (`github.com/adamhathcock/sharpcompress`).
- **AOT & Trimming:** Pure managed C#; when Release trimming is enabled on mobile targets, `SharpCompress` can be preserved if needed without native linker complexity.

---

## 3. Decision

**Approve and implement CBR support** in `MComic.Reader` using **`SharpCompress` `1.0.0`** through a dedicated format adapter (`CbrComicFormatAdapter` + `CbrArchiveContentSource`) implementing `IComicContentSource`.

### Implementation & Security Controls

1. **Binary signature validation:** Detect RAR4 (`Rar!\x1A\x07\x00`) and RAR5 (`Rar!\x1A\x07\x01\x00`) headers via `IComicFormatDetector` rather than trusting `.cbr` extensions alone. (Files named `.cbr` that are actually ZIP archives are handled cleanly by signature detection.)
2. **Entry path safety:** Enforce identical path-traversal checks as `CbzArchiveContentSource` (reject null bytes, rooted paths, drive prefixes, and `.`/`..` segments).
3. **Archive safety bounds:** Enforce `ReaderOptions.MaxArchiveEntries` (`5,000`), `MaxEntryUncompressedSizeBytes` (`50 MiB`), and `MaxTotalUncompressedSizeBytes` (`2 GiB`) during both inspection and streaming extraction.
4. **Encrypted / password-protected archives:** Explicitly detect encrypted RAR headers or entries and throw a descriptive `CorruptArchiveException` rather than hanging or leaking internal library exceptions.
5. **On-demand loading & caching:** Never extract the entire archive upfront. Serialize entry stream reads with a per-source `SemaphoreSlim`, stage each requested page into `IReaderPageCache` under an `IStorageResourceLeaseTracker` lease, and validate every page's binary header with `IImageMetadataInspector`.
6. **Provider independence:** `CbrArchiveContentSource` operates purely on seekable streams supplied by `ComicContentSourceFactory` (from local disk, offline storage, or any `IComicStorageProvider`).

---

## 4. Consequences

- **Positive:**
  - Unified reading experience across CBZ, CBR, and ImageFolder with zero duplication of `ComicReaderService`, `ComicReaderSession`, `ReaderNavigator`, or `ReaderViewModel`.
  - Zero native binary dependencies added for CBR; works identically across Windows, Android, iOS, and Mac Catalyst.
- **Known Limitations:**
  - Solid RAR archives require decompressing preceding entries in the solid block when seeking forward to a later page; `IReaderPageCache` mitigates repeat decompression once a page is cached.
  - Password-protected / encrypted CBR archives are intentionally unsupported and fail gracefully with a clear error.
  - Multi-volume split RAR archives (`.part1.rar`, `.r00`) are not supported.
