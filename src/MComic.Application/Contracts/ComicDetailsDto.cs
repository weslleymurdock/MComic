using MComic.Domain.Enums;

namespace MComic.Application.Contracts;

/// <summary>
/// Represents the detailed view of a comic book returned by application catalog services.
/// </summary>
/// <param name="Id">The unique identifier of the comic book.</param>
/// <param name="Title">The display title of the comic book.</param>
/// <param name="Description">The optional description of the comic book.</param>
/// <param name="Format">The comic file format.</param>
/// <param name="FileName">The original file or folder name.</param>
/// <param name="FileSizeBytes">The optional original file size in bytes.</param>
/// <param name="PageCount">The total page count.</param>
/// <param name="ProviderId">The identifier of the content provider.</param>
/// <param name="ResourceId">The provider-scoped resource identifier.</param>
/// <param name="CoverResourceId">The optional provider-scoped cover resource identifier.</param>
/// <param name="SeriesId">The optional series identifier.</param>
/// <param name="VolumeNumber">The optional volume number within the series.</param>
/// <param name="IssueNumber">The optional issue number label.</param>
/// <param name="ReadingOrder">The optional reading order within the series.</param>
/// <param name="Metadata">The publication metadata.</param>
/// <param name="ReadingProgress">The current reading progress snapshot.</param>
/// <param name="IsFavorite">Whether the comic book is marked as a favorite.</param>
/// <param name="IsAvailableOffline">Whether the comic book content is currently stored locally.</param>
/// <param name="CreatedAt">The creation timestamp.</param>
/// <param name="UpdatedAt">The last modification timestamp.</param>
public sealed record ComicDetailsDto(
    string Id,
    string Title,
    string? Description,
    ComicFormat Format,
    string FileName,
    long? FileSizeBytes,
    int PageCount,
    string ProviderId,
    string ResourceId,
    string? CoverResourceId,
    string? SeriesId,
    int? VolumeNumber,
    string? IssueNumber,
    int? ReadingOrder,
    ComicMetadataDto Metadata,
    ReadingProgressDto ReadingProgress,
    bool IsFavorite,
    bool IsAvailableOffline,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
