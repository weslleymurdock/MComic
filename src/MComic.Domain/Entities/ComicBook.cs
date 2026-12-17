using MComic.Domain.Enums;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Domain.Entities;

/// <summary>
/// Represents a comic book aggregate root, encapsulating its identity, file details, pages, series placement,
/// optional metadata, favorite status, and reading progress.
/// </summary>
/// <param name="id">The unique comic book identifier.</param>
/// <param name="title">The display title of the comic book.</param>
/// <param name="contentReference">The provider-independent reference to the comic content.</param>
/// <param name="fileInfo">The original file information and format.</param>
/// <param name="createdAt">The creation timestamp.</param>
/// <param name="description">An optional description of the comic book.</param>
/// <param name="coverReference">An optional provider-independent reference to the cover image.</param>
/// <param name="declaredPageCount">An optional initial page count when pages have not yet been enumerated.</param>
/// <param name="metadata">Optional publication metadata.</param>
public sealed class ComicBook(
    ComicId id,
    string title,
    ProviderContentReference contentReference,
    ComicFileInfo fileInfo,
    DateTimeOffset createdAt,
    string? description = null,
    ProviderContentReference? coverReference = null,
    int declaredPageCount = 0,
    ComicMetadata? metadata = null)
{
    /// <summary>
    /// Stores the ordered pages belonging to this comic book.
    /// </summary>
    private readonly List<ComicPage> _pages = [];

    /// <summary>
    /// Stores the known page count when individual pages have not been populated yet.
    /// </summary>
    private int _declaredPageCount = ValidatePageCount(declaredPageCount);

    /// <summary>
    /// Gets the unique, provider-independent identifier of the comic book.
    /// </summary>
    public ComicId Id { get; } = ValidateId(id);

    /// <summary>
    /// Gets the title of the comic book.
    /// </summary>
    public string Title { get; private set; } = ValidateTitle(title);

    /// <summary>
    /// Gets the optional description of the comic book.
    /// </summary>
    public string? Description { get; private set; } = NormalizeOptionalText(description);

    /// <summary>
    /// Gets the provider-independent reference to the comic content.
    /// </summary>
    public ProviderContentReference ContentReference { get; } = ValidateNotNull(contentReference, nameof(contentReference));

    /// <summary>
    /// Gets the optional provider-independent reference to the comic cover image.
    /// </summary>
    public ProviderContentReference? CoverReference { get; private set; } = coverReference;

    /// <summary>
    /// Gets the original file information associated with the comic book.
    /// </summary>
    public ComicFileInfo FileInfo { get; } = ValidateNotNull(fileInfo, nameof(fileInfo));

    /// <summary>
    /// Gets the comic book format derived from <see cref="FileInfo"/>.
    /// </summary>
    public ComicFormat Format => FileInfo.Format;

    /// <summary>
    /// Gets the ordered list of enumerated comic pages.
    /// </summary>
    public IReadOnlyList<ComicPage> Pages => _pages.AsReadOnly();

    /// <summary>
    /// Gets the total page count, preferring the count of enumerated <see cref="Pages"/> when populated.
    /// </summary>
    public int PageCount => _pages.Count > 0 ? _pages.Count : _declaredPageCount;

    /// <summary>
    /// Gets the optional identifier of the series this comic book belongs to.
    /// </summary>
    public SeriesId? SeriesId { get; private set; }

    /// <summary>
    /// Gets the optional volume number within the series.
    /// </summary>
    public int? VolumeNumber { get; private set; }

    /// <summary>
    /// Gets the optional issue number label (for example, <c>1</c>, <c>12.5</c>, or <c>Annual 1</c>).
    /// </summary>
    public string? IssueNumber { get; private set; }

    /// <summary>
    /// Gets the optional zero-based or positive reading order within a series or reading list.
    /// </summary>
    public int? ReadingOrder { get; private set; }

    /// <summary>
    /// Gets the optional publication and descriptive metadata for the comic book.
    /// </summary>
    public ComicMetadata Metadata { get; private set; } = metadata ?? ComicMetadata.Empty;

    /// <summary>
    /// Gets the current reading progress for the comic book.
    /// </summary>
    public ReadingProgress ReadingProgress { get; private set; } = ReadingProgress.CreateNotStarted(
        ValidateId(id),
        ValidatePageCount(declaredPageCount),
        createdAt);

    /// <summary>
    /// Gets a value indicating whether the comic book is marked as a favorite.
    /// </summary>
    public bool IsFavorite { get; private set; }

    /// <summary>
    /// Gets the timestamp when the comic book entity was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; } = createdAt;

    /// <summary>
    /// Gets the timestamp when the comic book entity was last modified.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; private set; } = createdAt;

    /// <summary>
    /// Updates the title and optional description of the comic book.
    /// </summary>
    /// <param name="title">The new non-empty title.</param>
    /// <param name="description">The new optional description.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="title"/> is null, empty, or whitespace.</exception>
    public void UpdateDetails(string title, string? description, DateTimeOffset updatedAt)
    {
        Title = ValidateTitle(title);
        Description = NormalizeOptionalText(description);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Replaces the comic book's publication metadata.
    /// </summary>
    /// <param name="metadata">The new metadata value object.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="metadata"/> is null.</exception>
    public void UpdateMetadata(ComicMetadata metadata, DateTimeOffset updatedAt)
    {
        Metadata = ValidateNotNull(metadata, nameof(metadata));
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Sets or clears the cover image reference for the comic book.
    /// </summary>
    /// <param name="coverReference">The new cover reference, or <see langword="null"/> to clear it.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void SetCover(ProviderContentReference? coverReference, DateTimeOffset updatedAt)
    {
        CoverReference = coverReference;
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Assigns the comic book to a series along with optional volume, issue, and reading order attributes.
    /// </summary>
    /// <param name="seriesId">The identifier of the target series.</param>
    /// <param name="volumeNumber">The optional positive volume number.</param>
    /// <param name="issueNumber">The optional issue number label.</param>
    /// <param name="readingOrder">The optional non-negative reading order.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="seriesId"/>, <paramref name="volumeNumber"/>, or <paramref name="readingOrder"/> is invalid.</exception>
    public void AssignToSeries(
        SeriesId seriesId,
        int? volumeNumber,
        string? issueNumber,
        int? readingOrder,
        DateTimeOffset updatedAt)
    {
        if (string.IsNullOrWhiteSpace(seriesId.Value))
        {
            throw new DomainValidationException(
                "Series identifier must be initialized.",
                nameof(seriesId));
        }

        if (volumeNumber is <= 0)
        {
            throw new DomainValidationException(
                "Volume number must be greater than zero when specified.",
                nameof(volumeNumber));
        }

        if (readingOrder is < 0)
        {
            throw new DomainValidationException(
                "Reading order cannot be negative.",
                nameof(readingOrder));
        }

        SeriesId = seriesId;
        VolumeNumber = volumeNumber;
        IssueNumber = NormalizeOptionalText(issueNumber);
        ReadingOrder = readingOrder;
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Removes the comic book from its assigned series and clears series-specific volume, issue, and reading order values.
    /// </summary>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void RemoveFromSeries(DateTimeOffset updatedAt)
    {
        SeriesId = null;
        VolumeNumber = null;
        IssueNumber = null;
        ReadingOrder = null;
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Replaces the enumerated pages of the comic book and reconciles <see cref="ReadingProgress"/>.
    /// </summary>
    /// <param name="pages">The ordered sequence of pages with contiguous zero-based indexes (<c>0..N-1</c>).</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <exception cref="DomainValidationException">
    /// Thrown when <paramref name="pages"/> is null, contains null entries, has duplicate indexes, or does not form a contiguous zero-based sequence.
    /// </exception>
    public void SetPages(IEnumerable<ComicPage> pages, DateTimeOffset updatedAt)
    {
        var pageList = ValidateNotNull(pages, nameof(pages)).ToList();

        if (pageList.Any(page => page is null))
        {
            throw new DomainValidationException(
                "Pages collection cannot contain null elements.",
                nameof(pages));
        }

        var orderedPages = pageList.OrderBy(page => page.Index).ToList();
        for (var i = 0; i < orderedPages.Count; i++)
        {
            if (orderedPages[i].Index != i)
            {
                throw new DomainValidationException(
                    $"Page indexes must be unique and contiguous starting at 0. Expected index {i}, found {orderedPages[i].Index}.",
                    nameof(pages));
            }
        }

        _pages.Clear();
        _pages.AddRange(orderedPages);
        _declaredPageCount = orderedPages.Count;
        ReadingProgress = ReadingProgress.WithTotalPages(orderedPages.Count, updatedAt);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Updates the reading progress to the specified page index and normalized position.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="lastPosition">The normalized position within the page (<c>0.0</c> to <c>1.0</c>).</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <param name="readingDirection">An optional reading direction override.</param>
    public void UpdateReadingProgress(
        int pageIndex,
        double lastPosition,
        DateTimeOffset updatedAt,
        ReadingDirection? readingDirection = null)
    {
        ReadingProgress = ReadingProgress.UpdatePage(pageIndex, lastPosition, updatedAt, readingDirection);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Marks the comic book as completely read.
    /// </summary>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void MarkAsCompleted(DateTimeOffset updatedAt)
    {
        ReadingProgress = ReadingProgress.MarkCompleted(updatedAt);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Resets the comic book's reading progress back to the unread state.
    /// </summary>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void ResetReadingProgress(DateTimeOffset updatedAt)
    {
        ReadingProgress = ReadingProgress.Reset(updatedAt);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Updates the reading direction without altering the current page position.
    /// </summary>
    /// <param name="readingDirection">The new reading direction.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void ChangeReadingDirection(ReadingDirection readingDirection, DateTimeOffset updatedAt)
    {
        ReadingProgress = ReadingProgress.WithReadingDirection(readingDirection, updatedAt);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Applies a pre-validated <see cref="ReadingProgress"/> snapshot belonging to this comic book.
    /// </summary>
    /// <param name="readingProgress">The reading progress to apply.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    /// <exception cref="DomainValidationException">
    /// Thrown when <paramref name="readingProgress"/> is null, belongs to a different comic, or has a mismatched page count.
    /// </exception>
    public void RestoreReadingProgress(ReadingProgress readingProgress, DateTimeOffset updatedAt)
    {
        var validated = ValidateNotNull(readingProgress, nameof(readingProgress));

        if (validated.ComicId != Id)
        {
            throw new DomainValidationException(
                "Reading progress does not belong to this comic book.",
                nameof(readingProgress));
        }

        ReadingProgress = validated.WithTotalPages(PageCount, updatedAt);
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Marks the comic book as a favorite.
    /// </summary>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void MarkAsFavorite(DateTimeOffset updatedAt)
    {
        SetFavorite(true, updatedAt);
    }

    /// <summary>
    /// Removes the comic book from favorites.
    /// </summary>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void UnmarkAsFavorite(DateTimeOffset updatedAt)
    {
        SetFavorite(false, updatedAt);
    }

    /// <summary>
    /// Sets the favorite state of the comic book.
    /// </summary>
    /// <param name="isFavorite"><see langword="true"/> to mark as favorite; <see langword="false"/> to unmark.</param>
    /// <param name="updatedAt">The modification timestamp.</param>
    public void SetFavorite(bool isFavorite, DateTimeOffset updatedAt)
    {
        if (IsFavorite == isFavorite)
        {
            return;
        }

        IsFavorite = isFavorite;
        UpdatedAt = updatedAt;
    }

    /// <summary>
    /// Validates that the comic identifier is initialized.
    /// </summary>
    /// <param name="id">The identifier to validate.</param>
    /// <returns>The validated <see cref="ComicId"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="id"/> is uninitialized.</exception>
    private static ComicId ValidateId(ComicId id)
    {
        if (string.IsNullOrWhiteSpace(id.Value))
        {
            throw new DomainValidationException(
                "Comic identifier must be initialized.",
                nameof(id));
        }

        return id;
    }

    /// <summary>
    /// Validates that the comic title is non-empty.
    /// </summary>
    /// <param name="title">The title to validate.</param>
    /// <returns>The trimmed title.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="title"/> is null, empty, or whitespace.</exception>
    private static string ValidateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainValidationException(
                "Comic title cannot be null, empty, or whitespace.",
                nameof(title));
        }

        return title.Trim();
    }

    /// <summary>
    /// Validates that a declared page count is non-negative.
    /// </summary>
    /// <param name="pageCount">The page count to validate.</param>
    /// <returns>The validated page count.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="pageCount"/> is negative.</exception>
    private static int ValidatePageCount(int pageCount)
    {
        if (pageCount < 0)
        {
            throw new DomainValidationException(
                "Page count cannot be negative.",
                nameof(pageCount));
        }

        return pageCount;
    }

    /// <summary>
    /// Validates that a required reference argument is not null.
    /// </summary>
    /// <typeparam name="T">The reference type being validated.</typeparam>
    /// <param name="value">The value to check.</param>
    /// <param name="propertyName">The parameter name for validation errors.</param>
    /// <returns>The non-null value.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="value"/> is null.</exception>
    private static T ValidateNotNull<T>(T? value, string propertyName)
        where T : class
    {
        if (value is null)
        {
            throw new DomainValidationException(
                $"{propertyName} cannot be null.",
                propertyName);
        }

        return value;
    }

    /// <summary>
    /// Trims optional text and converts whitespace-only strings to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The optional text to normalize.</param>
    /// <returns>The trimmed string, or <see langword="null"/>.</returns>
    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
