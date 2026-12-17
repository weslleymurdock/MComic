using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Reader.Models;

namespace MComic.Reader.Navigation;

/// <summary>
/// Thread-safe, UI-independent implementation of <see cref="IReaderNavigator"/> using zero-based page indexing
/// with non-wrapping boundary semantics.
/// </summary>
/// <param name="pageCount">The total number of pages in the comic (zero for an empty comic).</param>
/// <param name="initialPageIndex">The initial zero-based page index (clamped safely when out of range).</param>
/// <param name="initialDirection">The initial reading direction.</param>
/// <param name="initialMode">The initial reading mode.</param>
/// <param name="initialHasStarted">Whether the comic was previously started.</param>
/// <param name="initialIsCompleted">Whether the comic was previously completed.</param>
public sealed class ReaderNavigator(
    int pageCount,
    int initialPageIndex = 0,
    ReadingDirection initialDirection = ReadingDirection.LeftToRight,
    ReadingMode initialMode = ReadingMode.SinglePage,
    bool initialHasStarted = false,
    bool initialIsCompleted = false) : IReaderNavigator
{
    /// <summary>
    /// Synchronizes state mutations and snapshots.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Holds the validated total page count.
    /// </summary>
    private readonly int _pageCount = ValidatePageCount(pageCount);

    /// <summary>
    /// Holds the current zero-based page index.
    /// </summary>
    private int _currentPageIndex = ClampInitialPageIndex(pageCount, initialPageIndex);

    /// <summary>
    /// Holds the active reading direction.
    /// </summary>
    private ReadingDirection _readingDirection = ValidateReadingDirection(initialDirection);

    /// <summary>
    /// Holds the active reading mode.
    /// </summary>
    private ReadingMode _readingMode = ValidateReadingMode(initialMode);

    /// <summary>
    /// Tracks whether the user has started reading this comic.
    /// </summary>
    private bool _hasStarted = pageCount > 0 && initialHasStarted;

    /// <summary>
    /// Tracks whether the comic has reached completion.
    /// </summary>
    private bool _isCompleted = pageCount > 0 && initialIsCompleted &&
                                ClampInitialPageIndex(pageCount, initialPageIndex) == pageCount - 1;

    /// <inheritdoc />
    public ReaderNavigationState CurrentState
    {
        get
        {
            lock (_gate)
            {
                return BuildStateSnapshot();
            }
        }
    }

    /// <inheritdoc />
    public bool HasStarted
    {
        get
        {
            lock (_gate)
            {
                return _hasStarted;
            }
        }
    }

    /// <inheritdoc />
    public bool MoveFirst()
    {
        lock (_gate)
        {
            if (_pageCount == 0)
            {
                return false;
            }

            return ApplyTargetPage(0);
        }
    }

    /// <inheritdoc />
    public bool MoveLast()
    {
        lock (_gate)
        {
            if (_pageCount == 0)
            {
                return false;
            }

            return ApplyTargetPage(_pageCount - 1);
        }
    }

    /// <inheritdoc />
    public bool MoveNext()
    {
        lock (_gate)
        {
            if (_pageCount == 0 || _currentPageIndex >= _pageCount - 1)
            {
                return false;
            }

            return ApplyTargetPage(_currentPageIndex + 1);
        }
    }

    /// <inheritdoc />
    public bool MovePrevious()
    {
        lock (_gate)
        {
            if (_pageCount == 0 || _currentPageIndex <= 0)
            {
                return false;
            }

            return ApplyTargetPage(_currentPageIndex - 1);
        }
    }

    /// <inheritdoc />
    public bool MoveToPage(int pageIndex)
    {
        lock (_gate)
        {
            if (_pageCount == 0 || pageIndex < 0 || pageIndex >= _pageCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pageIndex),
                    pageIndex,
                    $"Page index {pageIndex} is out of range for a comic with {_pageCount} pages.");
            }

            return ApplyTargetPage(pageIndex);
        }
    }

    /// <inheritdoc />
    public bool SetReadingDirection(ReadingDirection readingDirection)
    {
        var validated = ValidateReadingDirection(readingDirection);
        lock (_gate)
        {
            if (_readingDirection == validated)
            {
                return false;
            }

            _readingDirection = validated;
            return true;
        }
    }

    /// <inheritdoc />
    public bool SetReadingMode(ReadingMode readingMode)
    {
        var validated = ValidateReadingMode(readingMode);
        lock (_gate)
        {
            if (_readingMode == validated)
            {
                return false;
            }

            _readingMode = validated;
            return true;
        }
    }

    /// <summary>
    /// Applies a validated target page index and updates started and completion flags.
    /// </summary>
    /// <param name="targetPageIndex">The validated zero-based target page index.</param>
    /// <returns><see langword="true"/> if the page index changed; otherwise, <see langword="false"/>.</returns>
    private bool ApplyTargetPage(int targetPageIndex)
    {
        var changed = _currentPageIndex != targetPageIndex;
        _currentPageIndex = targetPageIndex;
        _hasStarted = true;
        _isCompleted = targetPageIndex == _pageCount - 1;
        return changed;
    }

    /// <summary>
    /// Builds an immutable <see cref="ReaderNavigationState"/> from the current synchronized fields.
    /// </summary>
    /// <returns>The current navigation state snapshot.</returns>
    private ReaderNavigationState BuildStateSnapshot()
    {
        var hasPages = _pageCount > 0;
        var canMovePrevious = hasPages && _currentPageIndex > 0;
        var canMoveNext = hasPages && _currentPageIndex < _pageCount - 1;
        var isFirstPage = hasPages && _currentPageIndex == 0;
        var isLastPage = hasPages && _currentPageIndex == _pageCount - 1;

        return new ReaderNavigationState(
            CurrentPageIndex: _currentPageIndex,
            PageCount: _pageCount,
            ReadingDirection: _readingDirection,
            ReadingMode: _readingMode,
            HasPages: hasPages,
            CanMovePrevious: canMovePrevious,
            CanMoveNext: canMoveNext,
            IsFirstPage: isFirstPage,
            IsLastPage: isLastPage,
            IsCompleted: _isCompleted);
    }

    /// <summary>
    /// Validates that <paramref name="pageCount"/> is non-negative.
    /// </summary>
    /// <param name="pageCount">The page count to validate.</param>
    /// <returns>The validated page count.</returns>
    private static int ValidatePageCount(int pageCount)
    {
        if (pageCount < 0)
        {
            throw new ValidationException("Page count cannot be negative.");
        }

        return pageCount;
    }

    /// <summary>
    /// Clamps an initial page index into the valid range for <paramref name="pageCount"/>.
    /// </summary>
    /// <param name="pageCount">The total number of pages.</param>
    /// <param name="initialPageIndex">The candidate initial page index.</param>
    /// <returns>A valid zero-based page index (<c>0</c> when <paramref name="pageCount"/> is <c>0</c>).</returns>
    private static int ClampInitialPageIndex(int pageCount, int initialPageIndex)
    {
        if (pageCount <= 0)
        {
            return 0;
        }

        return Math.Clamp(initialPageIndex, 0, pageCount - 1);
    }

    /// <summary>
    /// Validates that <paramref name="readingDirection"/> is a defined <see cref="ReadingDirection"/> value.
    /// </summary>
    /// <param name="readingDirection">The reading direction to validate.</param>
    /// <returns>The validated reading direction.</returns>
    private static ReadingDirection ValidateReadingDirection(ReadingDirection readingDirection)
    {
        if (!Enum.IsDefined(readingDirection))
        {
            throw new ValidationException($"Reading direction '{readingDirection}' is not valid.");
        }

        return readingDirection;
    }

    /// <summary>
    /// Validates that <paramref name="readingMode"/> is a defined <see cref="ReadingMode"/> value.
    /// </summary>
    /// <param name="readingMode">The reading mode to validate.</param>
    /// <returns>The validated reading mode.</returns>
    private static ReadingMode ValidateReadingMode(ReadingMode readingMode)
    {
        if (!Enum.IsDefined(readingMode))
        {
            throw new ValidationException($"Reading mode '{readingMode}' is not valid.");
        }

        return readingMode;
    }
}
