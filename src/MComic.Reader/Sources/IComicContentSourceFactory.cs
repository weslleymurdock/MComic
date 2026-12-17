using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Reader.Sources;

/// <summary>
/// Creates <see cref="IComicContentSource"/> instances for library comics, local CBZ archives,
/// local image folders, provider-backed image folders, and downloaded <c>.mcomic</c> packages.
/// </summary>
public interface IComicContentSourceFactory
{
    /// <summary>
    /// Opens an <see cref="IComicContentSource"/> for the specified library <see cref="ComicBook"/>,
    /// preferring locally downloaded offline content when available.
    /// </summary>
    /// <param name="comic">The comic book domain entity to open.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> whose lifetime is owned by the caller.</returns>
    Task<IComicContentSource> OpenForComicAsync(
        ComicBook comic,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a local CBZ archive file directly from disk without extracting the full archive.
    /// </summary>
    /// <param name="filePath">The absolute or relative path to the local CBZ archive.</param>
    /// <param name="comicId">An optional comic identifier; when omitted, a deterministic local identifier is derived.</param>
    /// <param name="title">An optional display title; when omitted, the file name stem is used.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> whose lifetime is owned by the caller.</returns>
    Task<IComicContentSource> OpenLocalCbzAsync(
        string filePath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a local comic file (<c>.cbz</c>, <c>.cbr</c>, or <c>.pdf</c>) directly from disk,
    /// detecting its format via binary file signatures rather than trusting file extensions alone.
    /// </summary>
    /// <param name="filePath">The absolute or relative path to the local comic file.</param>
    /// <param name="comicId">An optional comic identifier; when omitted, a deterministic local identifier is derived.</param>
    /// <param name="title">An optional display title; when omitted, the file name stem is used.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> whose lifetime is owned by the caller.</returns>
    Task<IComicContentSource> OpenLocalFileAsync(
        string filePath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a local directory of comic page images directly from disk.
    /// </summary>
    /// <param name="directoryPath">The path to the local image directory.</param>
    /// <param name="comicId">An optional comic identifier; when omitted, a deterministic local identifier is derived.</param>
    /// <param name="title">An optional display title; when omitted, the directory name is used.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> whose lifetime is owned by the caller.</returns>
    Task<IComicContentSource> OpenLocalImageFolderAsync(
        string directoryPath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken);
}
