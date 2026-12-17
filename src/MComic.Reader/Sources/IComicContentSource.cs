using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Models;

namespace MComic.Reader.Sources;

/// <summary>
/// Represents an opened, format-agnostic comic content source capable of enumerating ordered pages
/// and opening individual page streams on demand.
/// </summary>
public interface IComicContentSource : IAsyncDisposable
{
    /// <summary>
    /// Gets the unique identifier of the comic book represented by this source.
    /// </summary>
    ComicId ComicId { get; }

    /// <summary>
    /// Gets the display title of the comic book.
    /// </summary>
    string Title { get; }

    /// <summary>
    /// Gets the comic format exposed by this content source.
    /// </summary>
    ComicFormat Format { get; }

    /// <summary>
    /// Gets the deterministically ordered list of discovered pages in this comic source.
    /// </summary>
    IReadOnlyList<ReaderPageInfo> Pages { get; }

    /// <summary>
    /// Gets the identified cover page candidate, or <see langword="null"/> if the comic has no pages.
    /// </summary>
    ReaderPageInfo? CoverCandidate { get; }

    /// <summary>
    /// Opens a readable, seekable stream positioned at byte 0 for the specified zero-based page index.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index to open.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A readable stream containing the raw page image bytes. The caller is responsible for disposing the stream.</returns>
    Task<Stream> OpenPageStreamAsync(int pageIndex, CancellationToken cancellationToken);
}
