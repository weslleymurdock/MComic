using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Sources;

/// <summary>
/// Format adapter opening RAR-based comic archives (<see cref="ComicFormat.Cbr"/>, RAR4 and RAR5).
/// </summary>
/// <param name="naturalComparer">The deterministic natural page order comparer.</param>
/// <param name="imageInspector">The image header and extension inspector.</param>
/// <param name="pageCache">The disposable page cache.</param>
/// <param name="options">The reader configuration options.</param>
public sealed class CbrComicFormatAdapter(
    INaturalPageOrderComparer naturalComparer,
    IImageMetadataInspector imageInspector,
    IReaderPageCache pageCache,
    IOptions<ReaderOptions> options) : IComicFormatAdapter
{
    /// <inheritdoc />
    public ComicFormat SupportedFormat => ComicFormat.Cbr;

    /// <inheritdoc />
    public bool CanOpen(ComicFormat detectedFormat) => detectedFormat == ComicFormat.Cbr;

    /// <inheritdoc />
    public Task<IComicContentSource> OpenAsync(
        ComicId comicId,
        string title,
        ComicFormat logicalFormat,
        Stream stream,
        CancellationToken cancellationToken)
    {
        var source = CbrArchiveContentSource.Open(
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
