using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Storage;

/// <summary>
/// Coordinates per-comic download execution to prevent duplicate concurrent downloads
/// of the same comic book and expose active download status for storage maintenance safety.
/// </summary>
public interface IDownloadExecutionCoordinator
{
    /// <summary>
    /// Acquires an exclusive asynchronous lease for downloading the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel waiting for the lease.</param>
    /// <returns>A disposable lease that releases the comic download slot when disposed.</returns>
    Task<IDisposable> AcquireAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a download operation is currently active for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <returns><see langword="true"/> if a download is currently in progress; otherwise, <see langword="false"/>.</returns>
    bool IsDownloadActive(ComicId comicId);
}
