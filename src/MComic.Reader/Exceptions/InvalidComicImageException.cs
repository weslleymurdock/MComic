namespace MComic.Reader.Exceptions;

/// <summary>
/// Represents an error raised when a comic page image is empty, truncated, corrupted, or uses an unsupported format.
/// </summary>
/// <param name="message">The technical error message describing the image validation failure.</param>
/// <param name="innerException">The optional underlying exception.</param>
public sealed class InvalidComicImageException(string message, Exception? innerException = null)
    : ReaderException(message, innerException);
