using MComic.Domain.ValueObjects;

namespace MComic.Reader.Exceptions;

/// <summary>
/// Represents an error raised when an operation is attempted on a comic reader session that has already been closed or disposed.
/// </summary>
/// <param name="comicId">The identifier of the comic associated with the closed session.</param>
public sealed class ReaderSessionClosedException(ComicId comicId)
    : ReaderException($"The reader session for comic '{comicId.Value}' has already been closed.")
{
    /// <summary>
    /// Gets the identifier of the comic associated with the closed session.
    /// </summary>
    public ComicId ComicId { get; } = comicId;
}
