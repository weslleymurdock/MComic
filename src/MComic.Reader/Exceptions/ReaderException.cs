using MComic.Application.Exceptions;

namespace MComic.Reader.Exceptions;

/// <summary>
/// Represents the base exception type for errors raised by the comic reader engine.
/// </summary>
/// <param name="message">The technical error message describing the reader failure.</param>
/// <param name="innerException">The optional underlying exception.</param>
public class ReaderException(string message, Exception? innerException = null)
    : MComicApplicationException(message, innerException);
