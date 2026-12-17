using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for inspecting and accessing locally available offline comic content.
/// </summary>
public interface ILocalLibraryService
{
    /// <summary>
    /// Retrieves all comic content descriptors currently available offline.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A read-only list of locally stored comic content descriptors.</returns>
    Task<IReadOnlyList<LocalComicContent>> GetLocallyAvailableComicsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves the local content descriptor for a specific comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The local content descriptor.</returns>
    Task<LocalComicContent> GetLocalComicContentAsync(string comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether the specified comic book is currently available offline.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns><see langword="true"/> if the comic content is stored locally; otherwise, <see langword="false"/>.</returns>
    Task<bool> IsAvailableOfflineAsync(string comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the locally stored offline content for the specified comic book if it exists.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous removal operation.</returns>
    Task RemoveLocalComicContentAsync(string comicId, CancellationToken cancellationToken);
}
