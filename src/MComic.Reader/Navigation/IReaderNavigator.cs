using MComic.Domain.Enums;
using MComic.Reader.Models;

namespace MComic.Reader.Navigation;

/// <summary>
/// Manages UI-independent page navigation state, reading direction, and reading mode for a comic reader session.
/// </summary>
public interface IReaderNavigator
{
    /// <summary>
    /// Gets the current immutable snapshot of navigation state.
    /// </summary>
    ReaderNavigationState CurrentState { get; }

    /// <summary>
    /// Gets a value indicating whether reading has started on a non-empty comic.
    /// </summary>
    bool HasStarted { get; }

    /// <summary>
    /// Moves to the first page (index <c>0</c>) if the comic has pages.
    /// </summary>
    /// <returns><see langword="true"/> if the current page index changed; otherwise, <see langword="false"/>.</returns>
    bool MoveFirst();

    /// <summary>
    /// Moves to the last page (index <c>PageCount - 1</c>) if the comic has pages.
    /// </summary>
    /// <returns><see langword="true"/> if the current page index changed; otherwise, <see langword="false"/>.</returns>
    bool MoveLast();

    /// <summary>
    /// Advances to the next page without wrapping past the final page.
    /// </summary>
    /// <returns><see langword="true"/> if navigation moved forward; otherwise, <see langword="false"/>.</returns>
    bool MoveNext();

    /// <summary>
    /// Moves to the previous page without wrapping before the first page.
    /// </summary>
    /// <returns><see langword="true"/> if navigation moved backward; otherwise, <see langword="false"/>.</returns>
    bool MovePrevious();

    /// <summary>
    /// Navigates directly to the specified zero-based page index.
    /// </summary>
    /// <param name="pageIndex">The target zero-based page index.</param>
    /// <returns><see langword="true"/> if the current page index changed; otherwise, <see langword="false"/>.</returns>
    bool MoveToPage(int pageIndex);

    /// <summary>
    /// Updates the active reading direction while preserving the current page index.
    /// </summary>
    /// <param name="readingDirection">The new reading direction.</param>
    /// <returns><see langword="true"/> if the reading direction changed; otherwise, <see langword="false"/>.</returns>
    bool SetReadingDirection(ReadingDirection readingDirection);

    /// <summary>
    /// Updates the active reading mode while preserving the current page index.
    /// </summary>
    /// <param name="readingMode">The new reading mode.</param>
    /// <returns><see langword="true"/> if the reading mode changed; otherwise, <see langword="false"/>.</returns>
    bool SetReadingMode(ReadingMode readingMode);
}
