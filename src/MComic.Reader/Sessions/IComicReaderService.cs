using MComic.Domain.ValueObjects;

namespace MComic.Reader.Sessions;

/// <summary>
/// Defines the entry point for opening provider-independent comic reader sessions.
/// </summary>
public interface IComicReaderService
{
    /// <summary>
    /// Opens a reader session for a comic book registered in the local library, restoring prior reading progress
    /// and preferring locally downloaded offline content when available.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the open operation.</param>
    /// <returns>An active <see cref="IComicReaderSession"/> owned by the caller.</returns>
    Task<IComicReaderSession> OpenComicAsync(
        ComicId comicId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a reader session directly over a local CBZ archive file without extracting the entire archive.
    /// </summary>
    /// <param name="filePath">The path to the local CBZ file.</param>
    /// <param name="comicId">An optional comic identifier used to correlate with library reading progress if present.</param>
    /// <param name="cancellationToken">The token used to cancel the open operation.</param>
    /// <returns>An active <see cref="IComicReaderSession"/> owned by the caller.</returns>
    Task<IComicReaderSession> OpenLocalCbzAsync(
        string filePath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a reader session directly over a local comic file (<c>.cbz</c>, <c>.cbr</c>, or <c>.pdf</c>),
    /// detecting its format from binary signatures and selecting the appropriate format adapter.
    /// </summary>
    /// <param name="filePath">The path to the local comic file.</param>
    /// <param name="comicId">An optional comic identifier used to correlate with library reading progress if present.</param>
    /// <param name="cancellationToken">The token used to cancel the open operation.</param>
    /// <returns>An active <see cref="IComicReaderSession"/> owned by the caller.</returns>
    Task<IComicReaderSession> OpenLocalFileAsync(
        string filePath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a reader session directly over a local directory containing comic page images.
    /// </summary>
    /// <param name="directoryPath">The path to the local image directory.</param>
    /// <param name="comicId">An optional comic identifier used to correlate with library reading progress if present.</param>
    /// <param name="cancellationToken">The token used to cancel the open operation.</param>
    /// <returns>An active <see cref="IComicReaderSession"/> owned by the caller.</returns>
    Task<IComicReaderSession> OpenLocalImageFolderAsync(
        string directoryPath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default);
}
