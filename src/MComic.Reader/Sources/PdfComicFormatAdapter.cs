using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Models;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Sources;

/// <summary>
/// Format adapter opening Portable Document Format comic documents (<see cref="ComicFormat.Pdf"/>)
/// via on-demand page rendering.
/// </summary>
/// <param name="pageCache">The disposable page cache.</param>
/// <param name="options">The reader configuration options.</param>
public sealed class PdfComicFormatAdapter(
    IReaderPageCache pageCache,
    IOptions<ReaderOptions> options) : IComicFormatAdapter
{
    /// <inheritdoc />
    public ComicFormat SupportedFormat => ComicFormat.Pdf;

    /// <inheritdoc />
    public bool CanOpen(ComicFormat detectedFormat) => detectedFormat == ComicFormat.Pdf;

    /// <inheritdoc />
    public Task<IComicContentSource> OpenAsync(
        ComicId comicId,
        string title,
        ComicFormat logicalFormat,
        Stream stream,
        CancellationToken cancellationToken)
    {
        var source = PdfDocumentContentSource.Open(
            comicId,
            title,
            logicalFormat,
            stream,
            pageCache,
            options.Value,
            cancellationToken);

        return Task.FromResult<IComicContentSource>(source);
    }
}
