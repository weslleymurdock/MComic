using MComic.Application.Contracts;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Storage;

/// <summary>
/// Defines local storage operations for offline comic content management.
/// </summary>
public interface ILocalComicStorage
{
    /// <summary>
    /// Determines whether local offline content exists for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns><see langword="true"/> if local content is available; otherwise, <see langword="false"/>.</returns>
    Task<bool> ExistsAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves the local content descriptor for a specific comic book, if available offline.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The <see cref="LocalComicContent"/> descriptor, or <see langword="null"/> if not downloaded.</returns>
    Task<LocalComicContent?> GetLocalContentAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves descriptors for all comic books currently stored locally.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A read-only list of all locally stored comic content descriptors.</returns>
    Task<IReadOnlyList<LocalComicContent>> GetAllLocalContentAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves comic content from a stream into local offline storage safely.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="fileInfo">The original file information and validated format.</param>
    /// <param name="content">The readable content stream to persist locally.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The descriptor for the newly stored local comic content.</returns>
    Task<LocalComicContent> SaveContentAsync(
        ComicId comicId,
        ComicFileInfo fileInfo,
        Stream content,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a readable stream for locally stored comic content.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A readable stream for the local comic content. The caller is responsible for disposing the stream.</returns>
    Task<Stream> OpenLocalReadAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes locally stored offline content for the specified comic book if it exists.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous deletion operation.</returns>
    Task DeleteAsync(ComicId comicId, CancellationToken cancellationToken);
}
