namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an explicit local persistence or storage failure, such as database corruption,
/// incompatible schema version, or unrecoverable storage I/O errors.
/// </summary>
/// <param name="message">The technical error message describing the persistence failure.</param>
/// <param name="innerException">The optional underlying exception that caused the failure.</param>
public sealed class PersistenceException(string message, Exception? innerException = null)
    : MComicApplicationException(message, innerException);
