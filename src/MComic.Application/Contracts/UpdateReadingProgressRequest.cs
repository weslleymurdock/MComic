using MComic.Domain.Enums;

namespace MComic.Application.Contracts;

/// <summary>
/// Represents a request to update the reading progress of a comic book.
/// </summary>
/// <param name="ComicId">The unique identifier of the comic book.</param>
/// <param name="PageIndex">The zero-based page index reached by the reader.</param>
/// <param name="LastPosition">The normalized position within the page (<c>0.0</c> to <c>1.0</c>).</param>
/// <param name="ReadingDirection">An optional reading direction update.</param>
public sealed record UpdateReadingProgressRequest(
    string ComicId,
    int PageIndex,
    double LastPosition = 0.0,
    ReadingDirection? ReadingDirection = null);
