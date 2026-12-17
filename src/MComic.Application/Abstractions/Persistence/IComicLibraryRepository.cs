using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Persistence;

/// <summary>
/// Defines persistence operations for storing and querying comic books and collections in the local library.
/// </summary>
public interface IComicLibraryRepository
{
    /// <summary>
    /// Retrieves a comic book by its unique identifier.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The matching <see cref="ComicBook"/>, or <see langword="null"/> if not found.</returns>
    Task<ComicBook?> GetComicByIdAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves all comic books currently stored in the library.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The list of comic books in the library.</returns>
    Task<IReadOnlyList<ComicBook>> GetAllComicsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves all comic books currently marked as favorites.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The list of favorite comic books.</returns>
    Task<IReadOnlyList<ComicBook>> GetFavoriteComicsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Persists a new or updated comic book in the library.
    /// </summary>
    /// <param name="comic">The comic book entity to save.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    Task SaveComicAsync(ComicBook comic, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves a comic collection by its unique identifier.
    /// </summary>
    /// <param name="collectionId">The unique collection identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The matching <see cref="ComicCollection"/>, or <see langword="null"/> if not found.</returns>
    Task<ComicCollection?> GetCollectionByIdAsync(CollectionId collectionId, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves all comic collections stored in the library.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The list of stored comic collections.</returns>
    Task<IReadOnlyList<ComicCollection>> GetCollectionsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Persists a new or updated comic collection in the library.
    /// </summary>
    /// <param name="collection">The comic collection entity to save.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    Task SaveCollectionAsync(ComicCollection collection, CancellationToken cancellationToken);
}
