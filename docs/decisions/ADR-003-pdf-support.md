# ADR-003: PDF Comic Rendering Support

- **Status:** Accepted
- **Date:** 2026-12-17
- **Stage:** Stage 07 — Additional Providers and Format Extensibility

---

## 1. Context

Users frequently store digital comics and graphic novels as **PDF** (`.pdf`) files in public cloud folders. MComic requires a **unified, provider-independent reading experience** where PDF comics use the same `IComicReaderSession`, `ReaderNavigator`, `IReaderPageCache`, reading progress persistence, zoom/fit modes, and `ReaderPage` UI as CBZ, CBR, and ImageFolder comics — without coupling `MComic.Reader` to platform-specific MAUI viewer controls.

---

## 2. Technical Evaluation

### 2.1 Candidate Libraries

| Option | License | Rendering Engine | .NET 11 & MAUI Platforms | Assessment |
|---|---|---|---|---|
| `Syncfusion.Maui.PdfToImageConverter` | Commercial (license key required) | Proprietary | Android, iOS, MacCatalyst, Windows | Rejected due to commercial licensing restrictions and MAUI coupling. |
| `PdfPig` (`UglyToad.PdfPig`) | Apache-2.0 | Managed parser only (no raster renderer) | All | Rejected — does not render PDF pages to raster images. |
| `Docnet.Core` | MIT | PDFium | Windows, Linux, macOS (no official iOS/Android MAUI targets) | Rejected due to missing mobile MAUI platform targets. |
| **`PDFtoImage` `6.0.0`** | **MIT** (with MIT `SkiaSharp` & Apache-2.0/BSD-3-Clause `PDFium`) | **PDFium + SkiaSharp** | **`net11.0`, `net11.0-android`, `net11.0-ios`, `net11.0-maccatalyst`, Windows/Linux/macOS** | **Selected.** Native `.NET 11` TFM, MIT license, full MAUI platform coverage, UI-independent rasterization to streams. |

### 2.2 NuGet Verification Evidence

Queried via `https://api.nuget.org/v3-flatcontainer/pdftoimage/index.json` and `https://api.nuget.org/v3-flatcontainer/pdftoimage/6.0.0/pdftoimage.nuspec`:

- **Package:** `PDFtoImage`
- **Latest Stable Version:** `6.0.0` (centrally managed in `Directory.Packages.props`)
- **License:** `MIT` (`https://licenses.nuget.org/MIT`)
- **Explicit Target Frameworks:** `net11.0`, `net11.0-android37.0`, `net11.0-ios27.2`, `net11.0-maccatalyst27.2`, `net10.0`, `net10.0-android36.0`, `net10.0-ios26.0`, `net10.0-maccatalyst26.0`, `netstandard2.1`
- **Transitive Dependencies:**
  - `SkiaSharp` `4.159.0` (MIT) + platform-specific `SkiaSharp.NativeAssets.*`
  - `bblanchon.PDFium.*` `160.0.8193` (Apache-2.0 / BSD-3-Clause) for Win32, Linux, macOS, Android, and iOS/MacCatalyst
- **Maintenance:** Actively maintained (`github.com/sungaila/PDFtoImage`), already updated for .NET 11 and iOS/MacCatalyst.

---

## 3. Decision

**Approve and implement PDF support** in `MComic.Reader` using **`PDFtoImage` `6.0.0`** through a provider-independent format adapter (`PdfComicFormatAdapter` + `PdfDocumentContentSource`) implementing `IComicContentSource`.

### Implementation & Resource Safety Controls

1. **Binary signature validation:** Detect `%PDF-` header via `IComicFormatDetector` rather than trusting `.pdf` file extensions alone.
2. **On-demand page rendering:** Never render the entire PDF document into memory. Each page is rendered on demand only when requested by `OpenPageStreamAsync(pageIndex, cancellationToken)` and staged as a PNG image in `IReaderPageCache` under an active `IStorageResourceLeaseTracker` lease.
3. **Bounded memory & DPI:** Render at a configurable, bounded DPI (`ReaderOptions.PdfRenderDpi`, default `150`, clamped `72..300`) and enforce `ReaderOptions.MaxArchiveEntries` as a maximum page count guard (`5,000` pages) and `MaxEntryUncompressedSizeBytes` (`50 MiB`) on rendered output.
4. **Thread-safe PDFium access:** PDFium operations are serialized via a synchronization gate (`SemaphoreSlim`) so concurrent prefetch and user navigation never race inside native PDFium calls.
5. **Cancellation & deterministic disposal:** Propagate `CancellationToken` before and during rendering and disk staging; dispose backing streams, leases, and rendered bitmaps deterministically.
6. **Password-protected & corrupt PDFs:** Explicitly detect password-protected/encrypted PDFs and malformed documents, translating them cleanly to `CorruptArchiveException` with clear English diagnostics.
7. **Zero Domain or UI coupling:** `PDFtoImage` is referenced only by `MComic.Reader` (and transitively resolved for platform native assets by `MComic`). `MComic.Domain` and `MComic.Application` remain completely free of PDF dependencies.

---

## 4. Consequences

- **Positive:**
  - PDF comics open through the exact same `ComicReaderService`, `ComicReaderSession`, `ReaderPage`, reading progress, zoom, fit modes, and offline/online flows as CBZ and CBR.
  - Zero commercial license obligations.
- **Known Limitations:**
  - Adds native `PDFium` and `SkiaSharp` runtime binaries to application packages (increasing package size).
  - Password-protected PDF documents are explicitly rejected with a clear error rather than prompting for passwords (password entry UI is out of scope for Stage 07).
  - **Minimum OS runtime versions enforced by `PDFtoImage` `6.0.0`:** Windows, Linux, macOS, Android 12+ (API 31), iOS 17.4+, and Mac Catalyst 17.4+. On older Android (API 24–30) or older Apple OS versions, `PdfDocumentContentSource` fails gracefully with `UnsupportedComicFormatException` while CBZ, CBR, and ImageFolder remain unaffected.
  - iOS and Mac Catalyst native packaging cannot be compiled on Windows hosts; compatibility is preserved via `PDFtoImage` `6.0.0`'s official `net11.0-ios` / `net11.0-maccatalyst` dependency groups and validated on `net11.0-windows10.0.19041.0` and `net11.0-android`.
