using MComic.Domain.Enums;

namespace MComic.Application.Contracts;

/// <summary>
/// Represents a concise summary of a comic book for catalog, discovery, and library listings.
/// </summary>
/// <param name="Id">The unique identifier of the comic book.</param>
/// <param name="Title">The display title of the comic book.</param>
/// <param name="Format">The comic file format.</param>
/// <param name="PageCount">The total page count, or <c>0</c> if pages have not been indexed yet.</param>
/// <param name="IsFavorite">Whether the comic book is marked as a favorite.</param>
/// <param name="CompletionPercentage">The reading completion percentage (<c>0.0</c> to <c>100.0</c>).</param>
/// <param name="IsCompleted">Whether the comic book has been completed.</param>
/// <param name="ProviderId">The identifier of the content provider hosting the comic.</param>
/// <param name="ResourceId">The provider-scoped resource identifier of the comic.</param>
/// <param name="CoverResourceId">The optional provider-scoped resource identifier for the cover image.</param>
public sealed record ComicSummaryDto(
    string Id,
    string Title,
    ComicFormat Format,
    int PageCount,
    bool IsFavorite,
    double CompletionPercentage,
    bool IsCompleted,
    string ProviderId,
    string ResourceId,
    string? CoverResourceId);
