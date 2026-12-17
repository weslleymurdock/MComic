using MComic.Models;

namespace MComic.Services.Downloads;

/// <summary>
/// Tracks active in-flight and recently failed comic downloads across screens while delegating
/// actual transfer execution to <see cref="MComic.Application.Services.IComicDownloadService"/>.
/// </summary>
public interface IDownloadTrackerService
{
    /// <summary>
    /// Occurs whenever an active or failed download entry is added, updated, completed, canceled, or removed.
    /// </summary>
    event EventHandler? StateChanged;

    /// <summary>
    /// Gets a snapshot of currently active download entries.
    /// </summary>
    IReadOnlyList<DownloadEntryItem> ActiveDownloads { get; }

    /// <summary>
    /// Gets a snapshot of recently failed download entries that can be retried or dismissed.
    /// </summary>
    IReadOnlyList<DownloadEntryItem> FailedDownloads { get; }

    /// <summary>
    /// Retrieves the active or failed download entry for the specified comic, if any.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <returns>The tracked <see cref="DownloadEntryItem"/>, or <see langword="null"/> if not tracked.</returns>
    DownloadEntryItem? GetEntry(string comicId);

    /// <summary>
    /// Starts or attaches to a download for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="overwriteExisting">Whether to overwrite existing local content.</param>
    /// <param name="cancellationToken">An optional external cancellation token.</param>
    /// <returns>A task that completes when the download finishes, fails, or is canceled.</returns>
    Task StartDownloadAsync(
        string comicId,
        string title,
        bool overwriteExisting = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an active download for the specified comic book if one is running.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    void CancelDownload(string comicId);

    /// <summary>
    /// Retries a previously failed download for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="cancellationToken">An optional external cancellation token.</param>
    /// <returns>A task representing the retry download operation.</returns>
    Task RetryDownloadAsync(string comicId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a failed download entry from the recent failures list.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    void DismissFailedDownload(string comicId);
}
