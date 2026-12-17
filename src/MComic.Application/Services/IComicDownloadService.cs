using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for downloading comic books from content providers into local offline storage.
/// </summary>
public interface IComicDownloadService
{
    /// <summary>
    /// Downloads a comic book from its storage provider into local offline storage.
    /// </summary>
    /// <param name="request">The download request parameters.</param>
    /// <param name="progress">An optional progress reporter receiving download updates.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The result describing the downloaded or already-available local comic content.</returns>
    Task<ComicDownloadResult> DownloadComicAsync(
        DownloadComicRequest request,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken);
}
