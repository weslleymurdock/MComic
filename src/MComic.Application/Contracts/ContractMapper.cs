using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Contracts;

/// <summary>
/// Provides internal mapping helpers from domain models to application contracts.
/// </summary>
internal static class ContractMapper
{
    /// <summary>
    /// Maps a <see cref="ComicBook"/> entity to a <see cref="ComicSummaryDto"/>.
    /// </summary>
    /// <param name="comic">The domain comic book.</param>
    /// <returns>The mapped summary DTO.</returns>
    internal static ComicSummaryDto ToSummaryDto(ComicBook comic)
    {
        return new ComicSummaryDto(
            comic.Id.Value,
            comic.Title,
            comic.Format,
            comic.PageCount,
            comic.IsFavorite,
            comic.ReadingProgress.CompletionPercentage,
            comic.ReadingProgress.IsCompleted,
            comic.ContentReference.ProviderId,
            comic.ContentReference.ResourceId,
            comic.CoverReference?.ResourceId);
    }

    /// <summary>
    /// Maps a <see cref="ComicBook"/> entity to a <see cref="ComicDetailsDto"/>.
    /// </summary>
    /// <param name="comic">The domain comic book.</param>
    /// <param name="isAvailableOffline">Indicates whether the comic content is stored locally.</param>
    /// <returns>The mapped details DTO.</returns>
    internal static ComicDetailsDto ToDetailsDto(ComicBook comic, bool isAvailableOffline)
    {
        return new ComicDetailsDto(
            comic.Id.Value,
            comic.Title,
            comic.Description,
            comic.Format,
            comic.FileInfo.FileName,
            comic.FileInfo.FileSizeBytes,
            comic.PageCount,
            comic.ContentReference.ProviderId,
            comic.ContentReference.ResourceId,
            comic.CoverReference?.ResourceId,
            comic.SeriesId?.Value,
            comic.VolumeNumber,
            comic.IssueNumber,
            comic.ReadingOrder,
            ToMetadataDto(comic.Metadata),
            ToReadingProgressDto(comic.ReadingProgress),
            comic.IsFavorite,
            isAvailableOffline,
            comic.CreatedAt,
            comic.UpdatedAt);
    }

    /// <summary>
    /// Maps a <see cref="ComicCollection"/> entity to a <see cref="ComicCollectionDto"/>.
    /// </summary>
    /// <param name="collection">The domain comic collection.</param>
    /// <returns>The mapped collection DTO.</returns>
    internal static ComicCollectionDto ToCollectionDto(ComicCollection collection)
    {
        return new ComicCollectionDto(
            collection.Id.Value,
            collection.Name,
            collection.Description,
            collection.ComicIds.Count,
            collection.SourceReference?.ProviderId,
            collection.SourceReference?.ResourceId);
    }

    /// <summary>
    /// Maps a <see cref="ComicMetadata"/> value object to a <see cref="ComicMetadataDto"/>.
    /// </summary>
    /// <param name="metadata">The domain metadata value object.</param>
    /// <returns>The mapped metadata DTO.</returns>
    internal static ComicMetadataDto ToMetadataDto(ComicMetadata metadata)
    {
        return new ComicMetadataDto(
            metadata.Writers,
            metadata.Artists,
            metadata.Publisher,
            metadata.PublishedDate,
            metadata.Language,
            metadata.Summary,
            metadata.Genres,
            metadata.Tags);
    }

    /// <summary>
    /// Maps a <see cref="ReadingProgress"/> value object to a <see cref="ReadingProgressDto"/>.
    /// </summary>
    /// <param name="progress">The domain reading progress.</param>
    /// <returns>The mapped reading progress DTO.</returns>
    internal static ReadingProgressDto ToReadingProgressDto(ReadingProgress progress)
    {
        return new ReadingProgressDto(
            progress.ComicId.Value,
            progress.CurrentPageIndex,
            progress.TotalPages,
            progress.LastPosition,
            progress.ReadingDirection,
            progress.HasStarted,
            progress.IsCompleted,
            progress.CompletionPercentage,
            progress.LastUpdatedAt);
    }
}
