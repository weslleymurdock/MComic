using MComic.Domain.Enums;
using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents the reading progress state for a comic book, enforcing valid page bounds and completion rules.
/// </summary>
public sealed class ReadingProgress
{
    /// <summary>
    /// Initializes a new <see cref="ReadingProgress"/> instance with validated state.
    /// </summary>
    /// <param name="comicId">The identifier of the comic book.</param>
    /// <param name="totalPages">The total number of pages in the comic book (zero for empty or unindexed comics).</param>
    /// <param name="currentPageIndex">The zero-based current page index.</param>
    /// <param name="lastPosition">The normalized reading position within the current page, from <c>0.0</c> to <c>1.0</c>.</param>
    /// <param name="readingDirection">The active reading direction.</param>
    /// <param name="isCompleted">Whether the comic book has been completed.</param>
    /// <param name="hasStarted">Whether reading has started.</param>
    /// <param name="lastUpdatedAt">The timestamp of the last progress update.</param>
    /// <exception cref="DomainValidationException">Thrown when any progress invariant is violated.</exception>
    public ReadingProgress(
        ComicId comicId,
        int totalPages,
        int currentPageIndex,
        double lastPosition,
        ReadingDirection readingDirection,
        bool isCompleted,
        bool hasStarted,
        DateTimeOffset lastUpdatedAt)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new DomainValidationException(
                "Comic identifier must be initialized.",
                nameof(comicId));
        }

        if (totalPages < 0)
        {
            throw new DomainValidationException(
                "Total pages cannot be negative.",
                nameof(totalPages));
        }

        if (!Enum.IsDefined(readingDirection))
        {
            throw new DomainValidationException(
                $"Reading direction '{readingDirection}' is not valid.",
                nameof(readingDirection));
        }

        if (double.IsNaN(lastPosition) || double.IsInfinity(lastPosition) || lastPosition < 0.0 || lastPosition > 1.0)
        {
            throw new DomainValidationException(
                "Last reading position must be between 0.0 and 1.0.",
                nameof(lastPosition));
        }

        if (totalPages == 0)
        {
            if (currentPageIndex != 0)
            {
                throw new DomainValidationException(
                    "Current page index must be 0 when total pages is 0.",
                    nameof(currentPageIndex));
            }

            if (isCompleted)
            {
                throw new DomainValidationException(
                    "An empty comic with 0 pages cannot be marked as completed.",
                    nameof(isCompleted));
            }

            if (hasStarted)
            {
                throw new DomainValidationException(
                    "An empty comic with 0 pages cannot be marked as started.",
                    nameof(hasStarted));
            }
        }
        else
        {
            if (currentPageIndex < 0 || currentPageIndex >= totalPages)
            {
                throw new DomainValidationException(
                    $"Current page index {currentPageIndex} is out of range for a comic with {totalPages} pages.",
                    nameof(currentPageIndex));
            }

            if (isCompleted && !hasStarted)
            {
                throw new DomainValidationException(
                    "Completed reading progress must also be marked as started.",
                    nameof(hasStarted));
            }
        }

        ComicId = comicId;
        TotalPages = totalPages;
        CurrentPageIndex = currentPageIndex;
        LastPosition = lastPosition;
        ReadingDirection = readingDirection;
        IsCompleted = isCompleted;
        HasStarted = hasStarted;
        LastUpdatedAt = lastUpdatedAt;
    }

    /// <summary>
    /// Gets the identifier of the comic book this progress belongs to.
    /// </summary>
    public ComicId ComicId { get; }

    /// <summary>
    /// Gets the total number of pages known for the comic book.
    /// </summary>
    public int TotalPages { get; }

    /// <summary>
    /// Gets the zero-based index of the current page.
    /// </summary>
    public int CurrentPageIndex { get; }

    /// <summary>
    /// Gets the normalized scroll or viewport position within the current page (<c>0.0</c> to <c>1.0</c>).
    /// </summary>
    public double LastPosition { get; }

    /// <summary>
    /// Gets the reading direction associated with this reading session.
    /// </summary>
    public ReadingDirection ReadingDirection { get; }

    /// <summary>
    /// Gets a value indicating whether the comic book has been completed.
    /// </summary>
    public bool IsCompleted { get; }

    /// <summary>
    /// Gets a value indicating whether the user has started reading the comic book.
    /// </summary>
    public bool HasStarted { get; }

    /// <summary>
    /// Gets the timestamp of the most recent reading progress update.
    /// </summary>
    public DateTimeOffset LastUpdatedAt { get; }

    /// <summary>
    /// Gets the calculated completion percentage from <c>0.0</c> to <c>100.0</c>.
    /// </summary>
    public double CompletionPercentage
    {
        get
        {
            if (TotalPages == 0 || !HasStarted)
            {
                return 0.0;
            }

            if (IsCompleted)
            {
                return 100.0;
            }

            var percentage = ((CurrentPageIndex + 1.0) / TotalPages) * 100.0;
            return Math.Clamp(Math.Round(percentage, 2, MidpointRounding.AwayFromZero), 0.0, 100.0);
        }
    }

    /// <summary>
    /// Creates an initial unread <see cref="ReadingProgress"/> instance for a comic book.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="totalPages">The total number of pages in the comic book.</param>
    /// <param name="timestamp">The creation timestamp.</param>
    /// <param name="readingDirection">The initial reading direction.</param>
    /// <returns>An unread <see cref="ReadingProgress"/> instance.</returns>
    public static ReadingProgress CreateNotStarted(
        ComicId comicId,
        int totalPages,
        DateTimeOffset timestamp,
        ReadingDirection readingDirection = ReadingDirection.LeftToRight)
    {
        return new ReadingProgress(
            comicId,
            totalPages,
            currentPageIndex: 0,
            lastPosition: 0.0,
            readingDirection,
            isCompleted: false,
            hasStarted: false,
            lastUpdatedAt: timestamp);
    }

    /// <summary>
    /// Returns a new <see cref="ReadingProgress"/> updated to the specified page index and position.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="lastPosition">The normalized position within the page (<c>0.0</c> to <c>1.0</c>).</param>
    /// <param name="updatedAt">The timestamp of the update.</param>
    /// <param name="readingDirection">An optional reading direction override.</param>
    /// <returns>The updated <see cref="ReadingProgress"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when the comic is empty or <paramref name="pageIndex"/> / <paramref name="lastPosition"/> is invalid.</exception>
    public ReadingProgress UpdatePage(
        int pageIndex,
        double lastPosition,
        DateTimeOffset updatedAt,
        ReadingDirection? readingDirection = null)
    {
        if (TotalPages == 0)
        {
            throw new DomainValidationException(
                "Cannot update reading page for a comic with 0 pages.",
                nameof(pageIndex));
        }

        var isCompleted = pageIndex == TotalPages - 1;
        return new ReadingProgress(
            ComicId,
            TotalPages,
            pageIndex,
            lastPosition,
            readingDirection ?? ReadingDirection,
            isCompleted,
            hasStarted: true,
            updatedAt);
    }

    /// <summary>
    /// Returns a new <see cref="ReadingProgress"/> marked as completed on the final page.
    /// </summary>
    /// <param name="updatedAt">The timestamp of the update.</param>
    /// <returns>The completed <see cref="ReadingProgress"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when the comic has 0 pages.</exception>
    public ReadingProgress MarkCompleted(DateTimeOffset updatedAt)
    {
        if (TotalPages == 0)
        {
            throw new DomainValidationException(
                "Cannot mark a comic with 0 pages as completed.",
                nameof(TotalPages));
        }

        return new ReadingProgress(
            ComicId,
            TotalPages,
            currentPageIndex: TotalPages - 1,
            lastPosition: 1.0,
            ReadingDirection,
            isCompleted: true,
            hasStarted: true,
            updatedAt);
    }

    /// <summary>
    /// Returns a new <see cref="ReadingProgress"/> reset to the unread state while preserving reading direction and page count.
    /// </summary>
    /// <param name="updatedAt">The timestamp of the reset.</param>
    /// <returns>The reset <see cref="ReadingProgress"/>.</returns>
    public ReadingProgress Reset(DateTimeOffset updatedAt)
    {
        return CreateNotStarted(ComicId, TotalPages, updatedAt, ReadingDirection);
    }

    /// <summary>
    /// Returns a new <see cref="ReadingProgress"/> with the specified reading direction.
    /// </summary>
    /// <param name="readingDirection">The new reading direction.</param>
    /// <param name="updatedAt">The timestamp of the change.</param>
    /// <returns>The updated <see cref="ReadingProgress"/>.</returns>
    public ReadingProgress WithReadingDirection(ReadingDirection readingDirection, DateTimeOffset updatedAt)
    {
        return new ReadingProgress(
            ComicId,
            TotalPages,
            CurrentPageIndex,
            LastPosition,
            readingDirection,
            IsCompleted,
            HasStarted,
            updatedAt);
    }

    /// <summary>
    /// Reconciles reading progress when the comic's total page count changes.
    /// </summary>
    /// <param name="newTotalPages">The new total page count.</param>
    /// <param name="updatedAt">The timestamp of the reconciliation.</param>
    /// <returns>The reconciled <see cref="ReadingProgress"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="newTotalPages"/> is negative.</exception>
    public ReadingProgress WithTotalPages(int newTotalPages, DateTimeOffset updatedAt)
    {
        if (newTotalPages < 0)
        {
            throw new DomainValidationException(
                "Total pages cannot be negative.",
                nameof(newTotalPages));
        }

        if (newTotalPages == 0)
        {
            return CreateNotStarted(ComicId, 0, updatedAt, ReadingDirection);
        }

        if (!HasStarted)
        {
            return CreateNotStarted(ComicId, newTotalPages, updatedAt, ReadingDirection);
        }

        var clampedPage = Math.Min(CurrentPageIndex, newTotalPages - 1);
        var isCompleted = IsCompleted && clampedPage == newTotalPages - 1;

        return new ReadingProgress(
            ComicId,
            newTotalPages,
            clampedPage,
            LastPosition,
            ReadingDirection,
            isCompleted,
            hasStarted: true,
            updatedAt);
    }
}
