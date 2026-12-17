using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for managing favorite comic books.
/// </summary>
public interface IFavoriteService
{
    /// <summary>
    /// Retrieves all comic books currently marked as favorites.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A read-only list of favorite comic summaries.</returns>
    Task<IReadOnlyList<ComicSummaryDto>> GetFavoritesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Updates the favorite status of a specific comic book.
    /// </summary>
    /// <param name="request">The favorite update request.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated comic summary DTO.</returns>
    Task<ComicSummaryDto> SetFavoriteAsync(SetFavoriteRequest request, CancellationToken cancellationToken);
}
