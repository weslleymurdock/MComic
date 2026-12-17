using MComic.Domain.Enums;

namespace MComic.Application.Contracts;

/// <summary>
/// Represents a provider-independent snapshot of a comic book's reading progress.
/// </summary>
/// <param name="ComicId">The unique identifier of the comic book.</param>
/// <param name="CurrentPageIndex">The zero-based current page index.</param>
/// <param name="TotalPages">The total number of pages known for the comic book.</param>
/// <param name="LastPosition">The normalized position within the current page (<c>0.0</c> to <c>1.0</c>).</param>
/// <param name="ReadingDirection">The active reading direction.</param>
/// <param name="HasStarted">Whether the user has started reading the comic book.</param>
/// <param name="IsCompleted">Whether the comic book has been completed.</param>
/// <param name="CompletionPercentage">The calculated completion percentage (<c>0.0</c> to <c>100.0</c>).</param>
/// <param name="LastUpdatedAt">The timestamp of the last progress update.</param>
public sealed record ReadingProgressDto(
    string ComicId,
    int CurrentPageIndex,
    int TotalPages,
    double LastPosition,
    ReadingDirection ReadingDirection,
    bool HasStarted,
    bool IsCompleted,
    double CompletionPercentage,
    DateTimeOffset LastUpdatedAt);
