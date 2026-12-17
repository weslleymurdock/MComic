using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Defines provider-independent comic discovery and metadata retrieval operations.
/// </summary>
public interface IComicProvider
{
    /// <summary>
    /// Gets the unique, case-insensitive identifier of this content provider (for example, <c>google-drive</c>).
    /// </summary>
    string ProviderId { get; }

    /// <summary>
    /// Gets the human-readable technical display name of this content provider.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Discovers comic collections exposed by this provider, optionally scoped to a root content reference.
    /// </summary>
    /// <param name="rootReference">An optional provider-scoped root reference from which to begin discovery.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The list of discovered comic collections.</returns>
    Task<IReadOnlyList<ComicCollection>> DiscoverCollectionsAsync(
        ProviderContentReference? rootReference,
        CancellationToken cancellationToken);

    /// <summary>
    /// Discovers comic books available within a specific provider collection.
    /// </summary>
    /// <param name="collectionReference">The provider-scoped reference identifying the collection.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The list of discovered comic books.</returns>
    Task<IReadOnlyList<ComicBook>> DiscoverComicsAsync(
        ProviderContentReference collectionReference,
        CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves publication metadata for a specific comic book hosted by this provider.
    /// </summary>
    /// <param name="comicReference">The provider-scoped reference identifying the comic book.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The retrieved comic metadata.</returns>
    Task<ComicMetadata> GetMetadataAsync(
        ProviderContentReference comicReference,
        CancellationToken cancellationToken);
}
