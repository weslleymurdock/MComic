using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for discovering comic collections and comic books from registered content providers.
/// </summary>
public interface IComicDiscoveryService
{
    /// <summary>
    /// Discovers comic collections from one specific provider or across all registered providers.
    /// </summary>
    /// <param name="request">The collection discovery request parameters.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A response containing the discovered comic collections.</returns>
    Task<GetCollectionsResponse> DiscoverCollectionsAsync(
        GetCollectionsRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Discovers available comic books inside a specific provider collection.
    /// </summary>
    /// <param name="request">The comic discovery request parameters.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A response containing the discovered comic summaries.</returns>
    Task<DiscoverComicsResponse> DiscoverComicsAsync(
        DiscoverComicsRequest request,
        CancellationToken cancellationToken);
}
