using System.Runtime.Versioning;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Exceptions;
using MComic.Reader.Models;
using PDFtoImage;

namespace MComic.Reader.Sources;

/// <summary>
/// Implements <see cref="IComicContentSource"/> over a PDF document (<c>.pdf</c>) by rendering individual pages
/// on demand into PNG streams staged in <see cref="IReaderPageCache"/> without loading the full document into memory.
/// </summary>
/// <param name="comicId">The unique comic book identifier.</param>
/// <param name="title">The comic display title.</param>
/// <param name="format">The logical comic format.</param>
/// <param name="pdfStream">The seekable backing PDF stream owned by this source.</param>
/// <param name="pages">The ordered list of PDF page descriptors.</param>
/// <param name="coverCandidate">The cover page candidate (first page when non-empty).</param>
/// <param name="pageCache">The disposable page cache used to stage rendered PNG pages safely.</param>
/// <param name="renderDpi">The clamped rasterization DPI.</param>
/// <param name="maxEntryUncompressedSizeBytes">The maximum permitted rendered PNG size in bytes.</param>
internal sealed class PdfDocumentContentSource(
    ComicId comicId,
    string title,
    ComicFormat format,
    Stream pdfStream,
    IReadOnlyList<ReaderPageInfo> pages,
    ReaderPageInfo? coverCandidate,
    IReaderPageCache pageCache,
    int renderDpi,
    long maxEntryUncompressedSizeBytes) : IComicContentSource
{
    /// <summary>
    /// Minimum permitted PDF rasterization DPI.
    /// </summary>
    internal const int MinRenderDpi = 72;

    /// <summary>
    /// Maximum permitted PDF rasterization DPI to protect mobile memory usage.
    /// </summary>
    internal const int MaxRenderDpi = 300;

    /// <summary>
    /// Serializes native PDFium rendering calls across this document instance.
    /// </summary>
    private readonly SemaphoreSlim _renderLock = new(1, 1);

    /// <summary>
    /// Tracks whether this content source has been disposed.
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    public ComicId ComicId { get; } = comicId;

    /// <inheritdoc />
    public string Title { get; } = title;

    /// <inheritdoc />
    public ComicFormat Format { get; } = format;

    /// <inheritdoc />
    public IReadOnlyList<ReaderPageInfo> Pages { get; } = pages;

    /// <inheritdoc />
    public ReaderPageInfo? CoverCandidate { get; } = coverCandidate;

    /// <summary>
    /// Opens and inspects a seekable PDF document stream, validating page count and encryption status without rendering pages.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="format">The logical comic format.</param>
    /// <param name="pdfStream">The readable, seekable PDF stream whose ownership transfers to the returned source on success.</param>
    /// <param name="pageCache">The disposable page cache.</param>
    /// <param name="options">The reader safety, DPI, and caching options.</param>
    /// <param name="cancellationToken">The token used to cancel inspection.</param>
    /// <returns>An initialized <see cref="PdfDocumentContentSource"/>.</returns>
    public static PdfDocumentContentSource Open(
        ComicId comicId,
        string title,
        ComicFormat format,
        Stream pdfStream,
        IReaderPageCache pageCache,
        ReaderOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdfStream);
        cancellationToken.ThrowIfCancellationRequested();

        if (!pdfStream.CanSeek)
        {
            throw new CorruptArchiveException($"The PDF stream for '{title}' must be seekable.");
        }

        if (!IsPdfRenderingSupportedOnCurrentPlatform())
        {
            throw new UnsupportedComicFormatException(
                ComicFormat.Pdf,
                "PDF rendering requires Windows, Linux, macOS, Android 12+ (API 31), iOS 17.4+, or Mac Catalyst 17.4+.");
        }

        var dpi = Math.Clamp(options.PdfRenderDpi, MinRenderDpi, MaxRenderDpi);

        try
        {
            pdfStream.Position = 0;
            var pageCount = GetPageCountOnSupportedPlatform(pdfStream);

            if (pageCount > options.MaxArchiveEntries)
            {
                throw new CorruptArchiveException(
                    $"PDF document '{title}' contains {pageCount} pages, exceeding the maximum allowed limit of {options.MaxArchiveEntries}.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            pdfStream.Position = 0;
            var pageSizes = pageCount > 0
                ? GetPageSizesOnSupportedPlatform(pdfStream)
                : [];

            var scale = dpi / 72.0;
            var pages = new List<ReaderPageInfo>(pageCount);

            for (var index = 0; index < pageCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int? pixelWidth = null;
                int? pixelHeight = null;

                if (index < pageSizes.Count)
                {
                    var size = pageSizes[index];
                    var w = (int)Math.Round(size.Width * scale);
                    var h = (int)Math.Round(size.Height * scale);
                    if (w > 0 && h > 0)
                    {
                        pixelWidth = w;
                        pixelHeight = h;
                    }
                }

                var fileName = $"page-{index + 1:D4}.png";
                pages.Add(new ReaderPageInfo(
                    Index: index,
                    ResourceKey: $"pdf/{dpi}dpi/{fileName}",
                    FileName: fileName,
                    Format: ComicImageFormat.Png,
                    Width: pixelWidth,
                    Height: pixelHeight,
                    SizeBytes: null,
                    IsCoverCandidate: index == 0));
            }

            var coverCandidate = pages.Count > 0 ? pages[0] : null;
            return new PdfDocumentContentSource(
                comicId,
                title,
                format,
                pdfStream,
                pages.AsReadOnly(),
                coverCandidate,
                pageCache,
                dpi,
                options.MaxEntryUncompressedSizeBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (CorruptArchiveException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw TranslatePdfException(title, ex);
        }
    }

    /// <inheritdoc />
    public async Task<Stream> OpenPageStreamAsync(int pageIndex, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (pageIndex < 0 || pageIndex >= Pages.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                pageIndex,
                $"Page index {pageIndex} is out of range for comic '{ComicId.Value}' with {Pages.Count} pages.");
        }

        var page = Pages[pageIndex];
        var cached = await pageCache.TryOpenCachedPageAsync(ComicId, page.ResourceKey, cancellationToken)
            .ConfigureAwait(false);
        if (cached is not null)
        {
            return cached;
        }

        await _renderLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();

            cached = await pageCache.TryOpenCachedPageAsync(ComicId, page.ResourceKey, cancellationToken)
                .ConfigureAwait(false);
            if (cached is not null)
            {
                return cached;
            }

            using var renderedPng = new MemoryStream();
            try
            {
                if (!IsPdfRenderingSupportedOnCurrentPlatform())
                {
                    throw new UnsupportedComicFormatException(
                        ComicFormat.Pdf,
                        "PDF rendering requires Windows, Linux, macOS, Android 12+ (API 31), iOS 17.4+, or Mac Catalyst 17.4+.");
                }

                pdfStream.Position = 0;
                RenderPagePngOnSupportedPlatform(renderedPng, pdfStream, pageIndex, renderDpi);
            }
            catch (UnsupportedComicFormatException)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw TranslatePdfException(Title, ex);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (renderedPng.Length == 0)
            {
                throw new CorruptArchiveException(
                    $"Failed to render page {pageIndex + 1} from PDF document '{Title}'.");
            }

            renderedPng.Position = 0;
            return await pageCache.StoreAndOpenPageAsync(
                    ComicId,
                    page.ResourceKey,
                    renderedPng,
                    maxEntryUncompressedSizeBytes,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _renderLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _renderLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await pdfStream.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _renderLock.Release();
            _renderLock.Dispose();
        }
    }

    /// <summary>
    /// Determines whether PDFium-backed PDF rendering is supported by the current operating system and platform version.
    /// </summary>
    /// <returns><see langword="true"/> if supported; otherwise, <see langword="false"/>.</returns>
    [SupportedOSPlatformGuard("windows")]
    [SupportedOSPlatformGuard("linux")]
    [SupportedOSPlatformGuard("macos")]
    [SupportedOSPlatformGuard("android31.0")]
    [SupportedOSPlatformGuard("ios17.4")]
    [SupportedOSPlatformGuard("maccatalyst17.4")]
    internal static bool IsPdfRenderingSupportedOnCurrentPlatform()
    {
        return OperatingSystem.IsWindows() ||
               OperatingSystem.IsLinux() ||
               OperatingSystem.IsMacOS() ||
               OperatingSystem.IsAndroidVersionAtLeast(31) ||
               OperatingSystem.IsIOSVersionAtLeast(17, 4) ||
               OperatingSystem.IsMacCatalystVersionAtLeast(17, 4);
    }

    /// <summary>
    /// Retrieves the PDF page count on a validated supported platform.
    /// </summary>
    /// <param name="stream">The seekable PDF stream positioned at byte 0.</param>
    /// <returns>The total number of PDF pages.</returns>
    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("linux")]
    [SupportedOSPlatform("macos")]
    [SupportedOSPlatform("android31.0")]
    [SupportedOSPlatform("ios17.4")]
    [SupportedOSPlatform("maccatalyst17.4")]
    private static int GetPageCountOnSupportedPlatform(Stream stream)
    {
        return Conversion.GetPageCount(stream, leaveOpen: true);
    }

    /// <summary>
    /// Retrieves the PDF page dimensions in points (at 72 DPI) on a validated supported platform.
    /// </summary>
    /// <param name="stream">The seekable PDF stream positioned at byte 0.</param>
    /// <returns>The ordered list of page sizes.</returns>
    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("linux")]
    [SupportedOSPlatform("macos")]
    [SupportedOSPlatform("android31.0")]
    [SupportedOSPlatform("ios17.4")]
    [SupportedOSPlatform("maccatalyst17.4")]
    private static IReadOnlyList<System.Drawing.SizeF> GetPageSizesOnSupportedPlatform(Stream stream)
    {
        return Conversion.GetPageSizes(stream, leaveOpen: true).ToList();
    }

    /// <summary>
    /// Renders a single PDF page to PNG bytes on a validated supported platform.
    /// </summary>
    /// <param name="destination">The writable stream receiving the rendered PNG bytes.</param>
    /// <param name="stream">The seekable PDF stream positioned at byte 0.</param>
    /// <param name="pageIndex">The zero-based PDF page index.</param>
    /// <param name="dpi">The clamped rasterization DPI.</param>
    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("linux")]
    [SupportedOSPlatform("macos")]
    [SupportedOSPlatform("android31.0")]
    [SupportedOSPlatform("ios17.4")]
    [SupportedOSPlatform("maccatalyst17.4")]
    private static void RenderPagePngOnSupportedPlatform(
        Stream destination,
        Stream stream,
        int pageIndex,
        int dpi)
    {
        var renderOptions = new RenderOptions(Dpi: dpi);
        Conversion.SavePng(
            destination,
            stream,
            page: pageIndex,
            leaveOpen: true,
            options: renderOptions);
    }

    /// <summary>
    /// Translates low-level PDFium/PDFtoImage errors into explicit reader exceptions, distinguishing password-protected documents.
    /// </summary>
    /// <param name="title">The comic display title.</param>
    /// <param name="exception">The caught PDF rendering exception.</param>
    /// <returns>A descriptive <see cref="CorruptArchiveException"/>.</returns>
    private static CorruptArchiveException TranslatePdfException(string title, Exception exception)
    {
        var message = exception.Message ?? string.Empty;
        if (message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("encrypt", StringComparison.OrdinalIgnoreCase) ||
            exception.GetType().Name.Contains("Password", StringComparison.OrdinalIgnoreCase))
        {
            return new CorruptArchiveException(
                $"The PDF document '{title}' is password-protected or encrypted, which is not supported.",
                exception);
        }

        return new CorruptArchiveException(
            $"The PDF document '{title}' is corrupted, malformed, or cannot be rendered.",
            exception);
    }
}
