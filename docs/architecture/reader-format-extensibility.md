# Reader Format Extensibility Architecture (Stage 07)

## 1. Overview

`MComic.Reader` separates format detection and format-specific content decoding from session management, navigation, caching, and UI presentation. `ComicReaderService`, `ComicReaderSession`, `ReaderNavigator`, and `ReaderViewModel` remain 100% format-agnostic and provider-independent.

```text
ComicReaderService ──▶ IComicContentSourceFactory (ComicContentSourceFactory)
                              │
                              ├──▶ IComicFormatDetector (ComicFormatDetector)
                              │       Inspects binary file signatures (ZIP, RAR4/RAR5, PDF)
                              │       and combines with declared ComicFormat metadata
                              │
                              └──▶ IEnumerable<IComicFormatAdapter>
                                      ├── CbzComicFormatAdapter  ──▶ CbzArchiveContentSource (System.IO.Compression)
                                      ├── CbrComicFormatAdapter  ──▶ CbrArchiveContentSource (SharpCompress 1.0.0)
                                      └── PdfComicFormatAdapter  ──▶ PdfDocumentContentSource (PDFtoImage 6.0.0)
```

Image folders (`ComicFormat.ImageFolder`) continue to use `LocalDirectoryImageFolderSource`, `ProviderImageFolderSource`, and downloaded `.mcomic` ZIP packages seamlessly.

---

## 2. Format Detection (`IComicFormatDetector`)

File extensions are never trusted alone:

| Detected Format | Binary Signature | Notes |
|---|---|---|
| `ComicFormat.Cbz` | `PK\x03\x04` (local file header) or `PK\x05\x06` (empty archive EOCD) | Matches `.cbz` and downloaded `.mcomic` ZIP packages. |
| `ComicFormat.Cbr` | `Rar!\x1A\x07\x00` (RAR4) or `Rar!\x1A\x07\x01\x00` (RAR5) | Matches `.cbr` RAR4/RAR5 archives. |
| `ComicFormat.Pdf` | `%PDF-` (`0x25 0x50 0x44 0x46 0x2D`) | Matches `.pdf` documents. |

When opening a stream, `ComicFormatDetector` inspects the leading bytes (restoring `stream.Position`), reconciles them with declared metadata, and rejects mismatched or unrecognized binary data cleanly (for example, a corrupt or plain-text file renamed to `.cbz`, `.cbr`, or `.pdf`). If a file named `.cbr` actually contains a ZIP archive (common in real-world comic distributions), signature detection identifies it accurately and selects the ZIP adapter safely.

---

## 3. Format Adapter Contract (`IComicFormatAdapter`)

```csharp
public interface IComicFormatAdapter
{
    ComicFormat SupportedFormat { get; }
    bool CanOpen(ComicFormat detectedFormat);
    Task<IComicContentSource> OpenAsync(
        ComicId comicId,
        string title,
        ComicFormat logicalFormat,
        Stream stream,
        CancellationToken cancellationToken);
}
```

- Each format adapter is registered via `TryAddEnumerable(ServiceDescriptor.Singleton<IComicFormatAdapter, ...>())` in `AddMComicReader(...)`.
- `ComicContentSourceFactory` resolves the matching adapter for both local files, offline `ILocalComicStorage` files, and cached remote files (streamed once into `{CacheDirectory}/Pages/{sha256}.archive.{ext}` under an active `IStorageResourceLeaseTracker` lease).
- Unsupported formats (`ComicFormat.Cb7`, `ComicFormat.Cbt`, `ComicFormat.Unknown`) fail gracefully with `UnsupportedComicFormatException`.

---

## 4. Supported Formats Summary

| Format | Status | Adapter / Source | Library & License | Safety & Resource Controls |
|---|---|---|---|---|
| **CBZ** (`.cbz`) | **Supported (Reference)** | `CbzComicFormatAdapter` / `CbzArchiveContentSource` | `System.IO.Compression` (.NET 11 BCL) | Path traversal rejection, entry count & uncompressed size caps, `IImageMetadataInspector`, `IReaderPageCache` + lease tracking. |
| **ImageFolder** | **Supported** | `LocalDirectoryImageFolderSource`, `ProviderImageFolderSource`, `.mcomic` ZIP | .NET 11 BCL | Root containment validation, natural sorting, on-demand streaming, lease tracking. |
| **CBR** (`.cbr`) | **Supported (Stage 07)** | `CbrComicFormatAdapter` / `CbrArchiveContentSource` | `SharpCompress` `1.0.0` (MIT) | RAR4 & RAR5 signature detection, path traversal rejection, entry count & uncompressed size caps, encrypted RAR rejection, `IImageMetadataInspector`, `IReaderPageCache` + lease tracking. |
| **PDF** (`.pdf`) | **Supported (Stage 07)** | `PdfComicFormatAdapter` / `PdfDocumentContentSource` | `PDFtoImage` `6.0.0` (MIT) + `SkiaSharp` + `PDFium` | `%PDF-` signature validation, bounded DPI (`ReaderOptions.PdfRenderDpi`, default `150`), max page limit, serialized PDFium access, on-demand PNG caching in `IReaderPageCache`, password/corrupt PDF rejection. |
| **CB7 / CBT** | **Unsupported** | None | N/A | Fails gracefully with `UnsupportedComicFormatException`. |
