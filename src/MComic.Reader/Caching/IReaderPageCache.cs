using MComic.Domain.ValueObjects;

namespace MComic.Reader.Caching;

/// <summary>
/// Manages disposable on-disk comic page cache files under <c>{CacheDirectory}/Pages/</c> with
/// active-resource lease protection so cache cleanup never deletes pages currently being read.
/// </summary>
public interface IReaderPageCache
{
    /// <summary>
    /// Attempts to open a previously cached page stream with an active resource lease.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="pageKey">The source-scoped page resource key.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>
    /// A readable, lease-tracked stream positioned at byte 0 if the page is cached; otherwise, <see langword="null"/>.
    /// The caller is responsible for disposing the returned stream.
    /// </returns>
    Task<Stream?> TryOpenCachedPageAsync(
        ComicId comicId,
        string pageKey,
        CancellationToken cancellationToken);

    /// <summary>
    /// Stages a page payload into the disposable page cache atomically (enforcing size limits) and opens a
    /// lease-tracked readable stream for it.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="pageKey">The source-scoped page resource key.</param>
    /// <param name="sourceStream">The readable source stream containing the page bytes.</param>
    /// <param name="maxBytes">The maximum number of bytes allowed for the page payload.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A readable, lease-tracked stream for the cached page. The caller owns and must dispose the stream.</returns>
    Task<Stream> StoreAndOpenPageAsync(
        ComicId comicId,
        string pageKey,
        Stream sourceStream,
        long maxBytes,
        CancellationToken cancellationToken);
}
