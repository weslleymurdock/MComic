namespace MComic.Reader.Exceptions;

/// <summary>
/// Represents an error raised when a comic archive is malformed, corrupted, or violates archive safety limits.
/// </summary>
/// <param name="message">The technical error message describing the archive failure.</param>
/// <param name="innerException">The optional underlying exception.</param>
public sealed class CorruptArchiveException(string message, Exception? innerException = null)
    : ReaderException(message, innerException);
