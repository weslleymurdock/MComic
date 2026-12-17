using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;

namespace MComic.Reader.Sources;

/// <summary>
/// Defines a format-specific adapter that opens a validated comic stream as an <see cref="IComicContentSource"/>.
/// </summary>
public interface IComicFormatAdapter
{
    /// <summary>
    /// Gets the primary <see cref="ComicFormat"/> handled by this adapter.
    /// </summary>
    ComicFormat SupportedFormat { get; }

    /// <summary>
    /// Determines whether this adapter can open a stream with the specified detected container format.
    /// </summary>
    /// <param name="detectedFormat">The binary-detected comic format.</param>
    /// <returns><see langword="true"/> if this adapter handles <paramref name="detectedFormat"/>; otherwise, <see langword="false"/>.</returns>
    bool CanOpen(ComicFormat detectedFormat);

    /// <summary>
    /// Opens the specified seekable stream as a format-agnostic <see cref="IComicContentSource"/>.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="title">The display title of the comic book.</param>
    /// <param name="logicalFormat">The logical <see cref="ComicFormat"/> exposed by the returned content source.</param>
    /// <param name="stream">The readable, seekable backing stream whose ownership transfers to the returned source on success.</param>
    /// <param name="cancellationToken">The token used to cancel opening and inspection.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> whose lifetime is owned by the caller.</returns>
    Task<IComicContentSource> OpenAsync(
        ComicId comicId,
        string title,
        ComicFormat logicalFormat,
        Stream stream,
        CancellationToken cancellationToken);
}
