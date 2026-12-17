using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Sources;

/// <summary>
/// Format adapter opening ZIP-based comic archives (<see cref="ComicFormat.Cbz"/> and ZIP-packaged <c>.mcomic</c> files).
/// </summary>
/// <param name="naturalComparer">The deterministic natural page order comparer.</param>
/// <param name="imageInspector">The image header and extension inspector.</param>
/// <param name="pageCache">The disposable page cache.</param>
/// <param name="options">The reader configuration options.</param>
public sealed class CbzComicFormatAdapter(
    INaturalPageOrderComparer naturalComparer,
    IImageMetadataInspector imageInspector,
    IReaderPageCache pageCache,
    IOptions<ReaderOptions> options) : IComicFormatAdapter
{
    /// <inheritdoc />
    public ComicFormat SupportedFormat => ComicFormat.Cbz;

    /// <inheritdoc />
    public bool CanOpen(ComicFormat detectedFormat) => detectedFormat == ComicFormat.Cbz;

    /// <inheritdoc />
    public Task<IComicContentSource> OpenAsync(
        ComicId comicId,
        string title,
        ComicFormat logicalFormat,
        Stream stream,
        CancellationToken cancellationToken)
    {
        var source = CbzArchiveContentSource.Open(
            comicId,
            title,
            logicalFormat,
            stream,
            naturalComparer,
            imageInspector,
            pageCache,
            options.Value,
            cancellationToken);

        return Task.FromResult<IComicContentSource>(source);
    }
}
