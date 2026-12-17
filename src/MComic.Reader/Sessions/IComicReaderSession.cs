using MComic.Domain.Enums;
using MComic.Reader.Models;

namespace MComic.Reader.Sessions;

/// <summary>
/// Represents an active, resource-owning comic reading session supporting on-demand page loading,
/// UI-independent navigation, reading direction and mode control, and reading progress persistence.
/// </summary>
public interface IComicReaderSession : IAsyncDisposable
{
    /// <summary>
    /// Gets the current navigation state snapshot.
    /// </summary>
    ReaderNavigationState NavigationState { get; }

    /// <summary>
    /// Gets the ordered list of page descriptors discovered in the comic.
    /// </summary>
    IReadOnlyList<ReaderPageInfo> Pages { get; }

    /// <summary>
    /// Gets the identified cover page candidate, or <see langword="null"/> if the comic has no pages.
    /// </summary>
    ReaderPageInfo? CoverCandidate { get; }

    /// <summary>
    /// Gets a value indicating whether this reader session has been closed or disposed.
    /// </summary>
    bool IsClosed { get; }

    /// <summary>
    /// Retrieves a snapshot of the session's identity, format, navigation state, and status.
    /// </summary>
    /// <returns>A <see cref="ReaderSessionInfo"/> snapshot.</returns>
    ReaderSessionInfo GetSessionInfo();

    /// <summary>
    /// Retrieves the metadata descriptor for the current page, or <see langword="null"/> if the comic has no pages.
    /// </summary>
    /// <returns>The current <see cref="ReaderPageInfo"/>, or <see langword="null"/>.</returns>
    ReaderPageInfo? GetCurrentPage();

    /// <summary>
    /// Retrieves the metadata descriptor for a specific zero-based page index.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <returns>The <see cref="ReaderPageInfo"/> for <paramref name="pageIndex"/>.</returns>
    ReaderPageInfo GetPageMetadata(int pageIndex);

    /// <summary>
    /// Loads and validates a specific page on demand, returning an owned <see cref="ReaderPageContent"/> handle.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index to load.</param>
    /// <param name="cancellationToken">The token used to cancel the load.</param>
    /// <returns>
    /// A <see cref="ReaderPageContent"/> containing validated metadata and a readable stream positioned at byte 0.
    /// The caller owns and must dispose the returned handle.
    /// </returns>
    Task<ReaderPageContent> LoadPageAsync(int pageIndex, CancellationToken cancellationToken);

    /// <summary>
    /// Loads and validates the current page on demand.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the load.</param>
    /// <returns>
    /// A <see cref="ReaderPageContent"/> for the current page. The caller owns and must dispose the returned handle.
    /// </returns>
    Task<ReaderPageContent> LoadCurrentPageAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Navigates to the first page and schedules or persists reading progress.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> MoveFirstAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Navigates to the last page and persists reading progress.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> MoveLastAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Navigates to the next page without wrapping past the last page.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> MoveNextAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Navigates to the previous page without wrapping before the first page.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> MovePreviousAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Navigates to the specified zero-based page index.
    /// </summary>
    /// <param name="pageIndex">The target zero-based page index.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> MoveToPageAsync(int pageIndex, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the reading direction while preserving the current page index, and persists the change.
    /// </summary>
    /// <param name="readingDirection">The new reading direction.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    Task<ReaderNavigationState> SetReadingDirectionAsync(
        ReadingDirection readingDirection,
        CancellationToken cancellationToken);

    /// <summary>
    /// Updates the logical reading mode while preserving the current page index.
    /// </summary>
    /// <param name="readingMode">The new reading mode.</param>
    /// <returns>The updated <see cref="ReaderNavigationState"/>.</returns>
    ReaderNavigationState SetReadingMode(ReadingMode readingMode);

    /// <summary>
    /// Explicitly flushes the current reading progress to persistence if the session is backed by a library comic.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task SaveProgressAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Closes the reader session, flushing any pending reading progress and releasing all owned content resources.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel pending progress flushing.</param>
    /// <returns>A task that completes when the session is closed and resources are released.</returns>
    Task CloseAsync(CancellationToken cancellationToken = default);
}
