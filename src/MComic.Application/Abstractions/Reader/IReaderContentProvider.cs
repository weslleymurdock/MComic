using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Reader;

/// <summary>
/// Defines provider-independent content access operations required by the comic reader engine.
/// </summary>
public interface IReaderContentProvider
{
    /// <summary>
    /// Retrieves the ordered list of pages available for reading a comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The ordered list of <see cref="ComicPage"/> descriptors.</returns>
    Task<IReadOnlyList<ComicPage>> GetPagesAsync(
        ComicId comicId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a readable image stream for a specific page of a comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="pageIndex">The zero-based page index to open.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A readable stream containing the page image data. The caller is responsible for disposing the stream.</returns>
    Task<Stream> OpenPageAsync(
        ComicId comicId,
        int pageIndex,
        CancellationToken cancellationToken);
}
