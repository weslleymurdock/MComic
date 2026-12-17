using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for browsing library collections, comic details, and comic metadata.
/// </summary>
public interface IComicCatalogService
{
    /// <summary>
    /// Retrieves all comic collections stored in the library.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A response containing the stored comic collections.</returns>
    Task<GetCollectionsResponse> GetCollectionsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves full details for a specific comic book, including reading progress and offline availability.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The comic book details DTO.</returns>
    Task<ComicDetailsDto> GetComicDetailsAsync(string comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves publication metadata for a specific comic book, refreshing from its provider when available.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="refreshFromProvider">Whether to fetch updated metadata from the comic's content provider.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The comic metadata DTO.</returns>
    Task<ComicMetadataDto> GetComicMetadataAsync(
        string comicId,
        bool refreshFromProvider,
        CancellationToken cancellationToken);
}
