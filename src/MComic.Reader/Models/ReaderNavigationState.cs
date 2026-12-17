using MComic.Domain.Enums;

namespace MComic.Reader.Models;

/// <summary>
/// Represents the UI-independent navigation state of a comic reader session.
/// </summary>
/// <param name="CurrentPageIndex">The current zero-based page index (<c>0</c> when the comic has no pages).</param>
/// <param name="PageCount">The total number of pages in the comic.</param>
/// <param name="ReadingDirection">The active reading direction.</param>
/// <param name="ReadingMode">The active reading mode.</param>
/// <param name="HasPages">Whether the comic contains at least one page.</param>
/// <param name="CanMovePrevious">Whether moving to the previous page is valid.</param>
/// <param name="CanMoveNext">Whether moving to the next page is valid.</param>
/// <param name="IsFirstPage">Whether the current page is the first page.</param>
/// <param name="IsLastPage">Whether the current page is the last page.</param>
/// <param name="IsCompleted">Whether the reading state is considered completed.</param>
public sealed record ReaderNavigationState(
    int CurrentPageIndex,
    int PageCount,
    ReadingDirection ReadingDirection,
    ReadingMode ReadingMode,
    bool HasPages,
    bool CanMovePrevious,
    bool CanMoveNext,
    bool IsFirstPage,
    bool IsLastPage,
    bool IsCompleted);
